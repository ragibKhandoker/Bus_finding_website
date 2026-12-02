# Boarding success model (F20 Phase 2 scaffold)

The app's live predictions come from the Phase 1 engine in the backend
(`backend/Services/BoardingPredictor.cs`: Bayesian smoothing of time-decayed reports). This folder is the
**optional** Phase 2 path: training a LightGBM or logistic-regression model offline. Nothing in the app imports
or calls it, so the app keeps working whether or not a model exists. Plugging a model in later means adding a
small prediction service and choosing it in the backend only when it is available and beats Phase 1 on the
validation report below.

## 1. Export the training data

Run against the database (read-only). Demo and suspicious reports are excluded, as in Phase 1.

```sql
\copy (
  SELECT r.id, r.bus_id, r.bus_stop_id, r.direction, r.reported_at, r.local_hour, r.day_type,
         (r.outcome = 'BOARDED')::int AS boarded, r.reason, r.crowd_level
  FROM boarding_reports r
  WHERE NOT r.is_demo AND NOT r.is_suspicious
  ORDER BY r.reported_at
) TO 'boarding_reports.csv' WITH CSV HEADER
```

For a local experiment you may include demo rows by removing `NOT r.is_demo`; never train a model that will
serve real users on demo rows.

## 2. Build features

```
python -m venv .venv && .venv\Scripts\activate      # Windows (source .venv/bin/activate elsewhere)
pip install -r requirements.txt
python prepare_dataset.py boarding_reports.csv features.parquet
```

Features per report, using **only reports before it** (no look-ahead):

| Feature | Meaning |
|---|---|
| `bus_id`, `stop_id` | categorical |
| `hour`, `day_of_week`, `day_type`, `is_holiday` | when (Dhaka time) |
| `recent_success_rate_7d`, `recent_n_7d` | same bus and stop, last 7 days |
| `hist_success_rate`, `hist_n` | same bus, stop, hour and day type, all earlier reports (smoothed) |
| `hist_failed_rate`, `hist_did_not_stop_rate` | the same window |
| `recent_crowd_high_share` | share of HIGH crowd reports, same bus and stop, last 7 days |

## 3. Train, validate, calibrate, version

```
python train.py features.parquet --model lightgbm      # or --model logreg
```

* **Time-based split**: the last `--valid-days` (default 14) days are validation; everything earlier is training.
  Never a random split, which would leak the future into training.
* **Evaluation**: log loss, Brier score and ROC AUC on validation, compared with the Phase 1 baseline
  (the smoothed historical rate) on the same rows. A model is only worth deploying if it beats the baseline.
* **Calibration**: isotonic calibration fitted on the validation window, so a "70%" means 70%.
* **Versioning**: each run writes `models/boarding-<UTC timestamp>/` with `model.pkl`, `metrics.json`
  (metrics, baseline metrics, row counts, date ranges, feature list) and `features.json`.

## 4. Retraining strategy

* Retrain weekly (or after every ~1,000 new real reports), always with the time-based split.
* Promote a new version only if validation log loss and Brier score are better than both the current model and
  the Phase 1 baseline; otherwise keep the current one.
* The backend must keep the Phase 1 rules for honesty: no probability below the minimum effective sample size,
  confidence always shown, and Phase 1 used whenever the model service is down.
