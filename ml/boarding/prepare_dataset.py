"""Builds the training table for the boarding success model from an export of boarding_reports.

Every feature of a report is computed only from reports made before it, so the model never sees the future.

Usage: python prepare_dataset.py boarding_reports.csv features.parquet [--holidays 2026-12-16,2026-03-26]
"""
import argparse

import numpy as np
import pandas as pd

DHAKA = "Asia/Dhaka"
PRIOR_SUCCESS, PRIOR_FAIL = 1.0, 1.0  # same Beta prior as the Phase 1 engine


def smoothed(successes, total):
    return (successes + PRIOR_SUCCESS) / (total + PRIOR_SUCCESS + PRIOR_FAIL)


def prior_counts(df, keys, value):
    """For each row, the count and sum of `value` over earlier rows with the same keys."""
    grouped = df.groupby(keys, sort=False)[value]
    return grouped.cumcount(), grouped.cumsum() - df[value]


def rolling_prior(df, keys, value, window):
    """Sum and count of `value` over the earlier rows with the same keys within `window` (e.g. '7D')."""
    sums, counts = [], []
    for _, g in df.groupby(keys, sort=False):
        s = g.set_index("reported_at")[value]
        rolled_sum = s.rolling(window, closed="left").sum().fillna(0).to_numpy()
        rolled_cnt = s.rolling(window, closed="left").count().fillna(0).to_numpy()
        sums.append(pd.Series(rolled_sum, index=g.index))
        counts.append(pd.Series(rolled_cnt, index=g.index))
    return pd.concat(sums).sort_index(), pd.concat(counts).sort_index()


def build(df, holidays):
    df = df.copy()
    # psql writes "2026-10-07 08:12:00.12+00" with or without fractional seconds, so parse each value on its own.
    df["reported_at"] = pd.to_datetime(df["reported_at"], utc=True, format="mixed")
    df = df.sort_values("reported_at").reset_index(drop=True)
    local = df["reported_at"].dt.tz_convert(DHAKA)
    df["hour"] = df["local_hour"].astype(int)
    df["day_of_week"] = local.dt.dayofweek
    df["is_holiday"] = local.dt.strftime("%Y-%m-%d").isin(holidays).astype(int)
    df["did_not_stop"] = (df["reason"] == "DID_NOT_STOP").astype(int)
    df["crowd_high"] = (df["crowd_level"] == "HIGH").astype(int)
    df["failed"] = 1 - df["boarded"]

    bucket = ["bus_id", "bus_stop_id", "hour", "day_type"]
    n, s = prior_counts(df, bucket, "boarded")
    df["hist_n"] = n
    df["hist_success_rate"] = smoothed(s, n)
    _, f = prior_counts(df, bucket, "failed")
    df["hist_failed_rate"] = np.where(n > 0, f / n.clip(lower=1), np.nan)
    _, d = prior_counts(df, bucket, "did_not_stop")
    df["hist_did_not_stop_rate"] = np.where(n > 0, d / n.clip(lower=1), np.nan)

    pair = ["bus_id", "bus_stop_id"]
    s7, n7 = rolling_prior(df, pair, "boarded", "7D")
    df["recent_n_7d"] = n7
    df["recent_success_rate_7d"] = smoothed(s7, n7)
    c7, cn7 = rolling_prior(df, pair, "crowd_high", "7D")
    df["recent_crowd_high_share"] = np.where(cn7 > 0, c7 / cn7.clip(lower=1), np.nan)

    df["stop_id"] = df["bus_stop_id"]
    for col in ("bus_id", "stop_id", "day_type"):
        df[col] = df[col].astype("category")
    keep = ["id", "reported_at", "bus_id", "stop_id", "hour", "day_of_week", "day_type", "is_holiday",
            "recent_success_rate_7d", "recent_n_7d", "hist_success_rate", "hist_n", "hist_failed_rate",
            "hist_did_not_stop_rate", "recent_crowd_high_share", "boarded"]
    return df[keep]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source")
    parser.add_argument("target")
    parser.add_argument("--holidays", default="", help="comma-separated Dhaka dates, YYYY-MM-DD")
    args = parser.parse_args()
    holidays = {h.strip() for h in args.holidays.split(",") if h.strip()}
    features = build(pd.read_csv(args.source), holidays)
    features.to_parquet(args.target, index=False)
    print(f"Wrote {len(features)} rows to {args.target}")


if __name__ == "__main__":
    main()
