"""Trains, validates, calibrates and versions the boarding success model.

Time-based split (the last --valid-days are validation), metrics compared with the Phase 1 baseline
(hist_success_rate: the smoothed historical rate), isotonic calibration, and a versioned output folder.

Usage: python train.py features.parquet [--model lightgbm|logreg] [--valid-days 14] [--out models]
"""
import argparse
import json
from datetime import datetime, timedelta, timezone
from pathlib import Path

import joblib
import numpy as np
import pandas as pd
from sklearn.calibration import CalibratedClassifierCV
from sklearn.compose import ColumnTransformer
from sklearn.impute import SimpleImputer
from sklearn.linear_model import LogisticRegression
from sklearn.metrics import brier_score_loss, log_loss, roc_auc_score
from sklearn.pipeline import Pipeline
from sklearn.preprocessing import OneHotEncoder, StandardScaler

CATEGORICAL = ["bus_id", "stop_id", "day_type"]
NUMERIC = ["hour", "day_of_week", "is_holiday", "recent_success_rate_7d", "recent_n_7d", "hist_success_rate", "hist_n",
           "hist_failed_rate", "hist_did_not_stop_rate", "recent_crowd_high_share"]


def metrics(y, p):
    p = np.clip(p, 1e-6, 1 - 1e-6)
    out = {"log_loss": float(log_loss(y, p)), "brier": float(brier_score_loss(y, p))}
    out["roc_auc"] = float(roc_auc_score(y, p)) if len(set(y)) > 1 else None
    return out


def make_model(kind):
    if kind == "lightgbm":
        import lightgbm as lgb  # imported here so logreg runs without LightGBM installed
        return lgb.LGBMClassifier(n_estimators=300, learning_rate=0.05, num_leaves=31, min_child_samples=20,
                                  subsample=0.9, colsample_bytree=0.9, random_state=20261202, verbose=-1)
    pre = ColumnTransformer([
        ("cat", OneHotEncoder(handle_unknown="ignore", min_frequency=5), CATEGORICAL),
        ("num", Pipeline([("impute", SimpleImputer(strategy="median")), ("scale", StandardScaler())]), NUMERIC),
    ])
    return Pipeline([("pre", pre), ("clf", LogisticRegression(max_iter=2000, C=1.0))])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("features")
    parser.add_argument("--model", choices=["lightgbm", "logreg"], default="lightgbm")
    parser.add_argument("--valid-days", type=int, default=14)
    parser.add_argument("--out", default="models")
    args = parser.parse_args()

    df = pd.read_parquet(args.features).sort_values("reported_at")
    for col in CATEGORICAL:
        df[col] = df[col].astype("category")
    cutoff = df["reported_at"].max() - timedelta(days=args.valid_days)
    train, valid = df[df["reported_at"] <= cutoff], df[df["reported_at"] > cutoff]
    if len(train) < 200 or len(valid) < 50 or train["boarded"].nunique() < 2:
        raise SystemExit(f"Not enough data to train honestly (train={len(train)}, valid={len(valid)}).")

    features = CATEGORICAL + NUMERIC
    model = make_model(args.model)
    model.fit(train[features], train["boarded"])
    raw = model.predict_proba(valid[features])[:, 1]

    # Isotonic calibration on the validation window (prefit model), so probabilities mean what they say.
    calibrated = CalibratedClassifierCV(model, method="isotonic", cv="prefit")
    calibrated.fit(valid[features], valid["boarded"])
    cal = calibrated.predict_proba(valid[features])[:, 1]

    baseline = valid["hist_success_rate"].fillna(0.5).to_numpy()
    report = {
        "model": args.model,
        "created_at": datetime.now(timezone.utc).isoformat(),
        "rows": {"train": int(len(train)), "valid": int(len(valid))},
        "train_range": [str(train["reported_at"].min()), str(train["reported_at"].max())],
        "valid_range": [str(valid["reported_at"].min()), str(valid["reported_at"].max())],
        "features": features,
        "valid_raw": metrics(valid["boarded"], raw),
        "valid_calibrated_in_sample": metrics(valid["boarded"], cal),
        "phase1_baseline": metrics(valid["boarded"], baseline),
        "note": "Calibrated metrics are measured on the window used to calibrate; judge the model on valid_raw vs phase1_baseline.",
    }
    report["beats_baseline"] = report["valid_raw"]["log_loss"] < report["phase1_baseline"]["log_loss"] \
        and report["valid_raw"]["brier"] < report["phase1_baseline"]["brier"]

    version = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    folder = Path(args.out) / f"boarding-{version}"
    folder.mkdir(parents=True, exist_ok=False)
    joblib.dump(calibrated, folder / "model.pkl")
    (folder / "metrics.json").write_text(json.dumps(report, indent=2))
    (folder / "features.json").write_text(json.dumps({"categorical": CATEGORICAL, "numeric": NUMERIC}, indent=2))
    print(json.dumps(report, indent=2))
    print(f"Saved {folder}")


if __name__ == "__main__":
    main()
