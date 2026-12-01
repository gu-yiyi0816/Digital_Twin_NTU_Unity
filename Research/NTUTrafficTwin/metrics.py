"""Explicit SUMO trip cohorts and fixed-window research metrics.

summary.ended is never treated as arrivals, and summary.meanWaitingTime is not
used as on-road waiting. write-unfinished vaporized='end' is normal censoring.
"""
from __future__ import annotations
import csv
import math
from pathlib import Path
import xml.etree.ElementTree as ET


def number(value, default=0.0):
    try:
        parsed = float(value)
        return parsed if math.isfinite(parsed) else default
    except (TypeError, ValueError):
        return default


def summarize_run(run_dir: Path, metadata: dict) -> dict:
    run_dir = Path(run_dir)
    completed, unfinished, abnormal, not_inserted_records = [], [], [], []
    warnings = []
    xml_valid = True
    records = []
    try:
        for _, item in ET.iterparse(run_dir / "tripinfo.xml", events=("end",)):
            if item.tag != "tripinfo":
                continue
            arrival = number(item.get("arrival"), -1)
            depart = number(item.get("depart"), -1)
            vaporized = item.get("vaporized", "")
            row = {"id": item.get("id", ""), "typeId": item.get("vType", ""),
                   "depart": depart, "arrival": arrival, "duration": number(item.get("duration")),
                   "waitingTime": number(item.get("waitingTime")), "timeLoss": number(item.get("timeLoss")),
                   "departDelay": number(item.get("departDelay")), "routeLength": number(item.get("routeLength")),
                   "vaporized": vaporized}
            if depart < 0:
                row["cohort"] = "not_inserted"
                not_inserted_records.append(row)
            elif arrival >= 0 and not vaporized:
                row["cohort"] = "completed"
                completed.append(row)
            elif arrival < 0 and vaporized in ("", "end"):
                row["cohort"] = "unfinished_at_stop"
                unfinished.append(row)
            else:
                row["cohort"] = "abnormal_removed"
                abnormal.append(row)
            records.append(row)
            item.clear()
    except (OSError, ET.ParseError) as error:
        xml_valid = False
        warnings.append("tripinfo incomplete or unavailable: " + str(error))
    if records:
        with (run_dir / "trip_cohorts.csv").open("w", newline="", encoding="utf-8") as stream:
            writer = csv.DictWriter(stream, fieldnames=list(records[0]))
            writer.writeheader()
            writer.writerows(records)
    start = number(metadata.get("observationStart"), 0)
    observed_end = number(metadata.get("observationEnd", metadata.get("simulationTime")), start)
    expected_end = number(metadata.get("expectedSimulationEnd", metadata.get("plannedEnd")), observed_end)
    observed_duration = max(0, observed_end - start)
    expected_duration = max(0, expected_end - start)
    full_horizon = expected_duration > 0 and observed_duration + 1e-6 >= expected_duration
    departed = int(metadata.get("departedCount", len(completed) + len(unfinished) + len(abnormal)))
    traci_arrived = int(metadata.get("arrivedCount", len(completed)))
    active = int(metadata.get("activeVehicleCount", len(unfinished)))
    planned = int(metadata.get("plannedDemandCount", 0))
    planned_known = bool(metadata.get("plannedDemandKnown", False))
    not_departed = planned-departed if planned_known else -1
    residual = departed-len(completed)-len(unfinished)-len(abnormal) if xml_valid else -1
    arrived_consistent = xml_valid and traci_arrived == len(completed)
    active_consistent = xml_valid and active == len(unfinished)
    if xml_valid and residual != 0:
        warnings.append("Departed cohort residual is unaccounted; do not assume it is zero or a specific removal cause.")
    if not arrived_consistent:
        warnings.append("TraCI arrivals and normal completed trip records do not agree or trip XML is incomplete.")
    if not active_consistent:
        warnings.append("Active-at-stop and censored trip records differ; inspect trip cohorts.")
    if planned_known and not_departed < 0:
        warnings.append("More departures than enumerated planned demand; input counting is incomplete.")
    if unfinished or not_departed > 0:
        warnings.append("Completed-only means are censored: unfinished and not-departed demand must be reported alongside them.")
    summary_waiting, insertion_delay, summary_time = -1, 0.0, -1.0
    try:
        last = None
        for _, item in ET.iterparse(run_dir / "summary.xml", events=("end",)):
            if item.tag == "step":
                last = dict(item.attrib)
                item.clear()
        if last is not None:
            summary_waiting = int(number(last.get("waiting"), -1))
            insertion_delay = number(last.get("meanWaitingTime"))
            summary_time = number(last.get("time"), -1)
    except (OSError, ET.ParseError):
        warnings.append("Summary insertion waiting not available.")
    mean = lambda key: sum(r[key] for r in completed)/len(completed) if completed else 0.0
    completed_valid = xml_valid and bool(completed)
    result = {"runId": metadata.get("runId", run_dir.name), "scenarioId": metadata.get("scenarioId", ""),
              "strategy": metadata.get("strategy", ""), "seed": metadata.get("seed", 0), "status": metadata.get("status", "unknown"),
              "runDirectory": str(run_dir.resolve()), "simulationTime": observed_end,
              "plannedDemandCount": planned, "plannedDemandKnown": planned_known, "departedCount": departed,
              "arrivedCount": traci_arrived, "activeVehicleCount": active, "notDepartedCount": not_departed,
              "completedTripCount": len(completed), "unfinishedTripCount": len(unfinished), "abnormalRemovedCount": len(abnormal),
              "totalUnfinishedDemandCount": planned-len(completed) if planned_known and xml_valid else -1,
              "notInsertedTripRecordCount": len(not_inserted_records), "unaccountedCount": residual,
              "meanCompletedDuration": mean("duration"), "meanCompletedWaiting": mean("waitingTime"),
              "meanCompletedTimeLoss": mean("timeLoss"), "meanCompletedDepartureDelay": mean("departDelay"),
              "completedMetricsValid": completed_valid, "tripXmlValid": xml_valid,
              "arrivalsConsistent": arrived_consistent, "activeConsistent": active_consistent,
              "observationStart": start, "observationEnd": observed_end, "observationSeconds": observed_duration,
              "expectedObservationSeconds": expected_duration, "fullObservationHorizon": full_horizon,
              "throughputVehiclesPerHour": len(completed)/expected_duration*3600 if expected_duration > 0 and xml_valid else 0,
              "throughputValid": xml_valid and full_horizon and expected_duration > 0,
              "observedThroughputVehiclesPerHour": len(completed)/observed_duration*3600 if observed_duration > 0 and xml_valid else 0,
              "completionRate": len(completed)/planned if planned_known and planned > 0 and xml_valid else 0,
              "completionRateValid": planned_known and planned > 0 and xml_valid,
              "summaryPendingInsertionCount": summary_waiting, "summaryFinalTime": summary_time,
              "meanInsertionDelaySeconds": insertion_delay,
              "teleportStartedCount": metadata.get("teleportStartedCount", 0), "collidingVehicleEvents": metadata.get("collidingVehicleEvents", 0),
              "strategyRerouteAttempts": metadata.get("strategyRerouteAttempts", 0), "strategyRouteChanges": metadata.get("strategyRouteChanges", 0),
              "networkHash": metadata.get("networkHash", ""), "demandHash": metadata.get("demandHash", ""),
              "scenarioHash": metadata.get("scenarioHash", ""), "startedAt": metadata.get("startedAt", ""), "endedAt": metadata.get("endedAt", ""),
              "comparisonEligible": metadata.get("status") == "completed" and full_horizon and xml_valid and arrived_consistent
                  and active_consistent and residual == 0 and planned_known and not_departed >= 0 and not abnormal
                  and metadata.get("teleportStartedCount", 0) == 0 and metadata.get("collidingVehicleEvents", 0) == 0,
              "metricNotes": "Completed means include only arrival>=0 with empty vaporized. vaporized=end and arrival<0 are censored unfinished trips. Summary time is not the observation denominator. Insertion delay is separate from on-road waiting.",
              "warnings": warnings}
    return result


def completed_ids(result):
    if result is None:
        return None
    file=Path(result["runDirectory"])/"trip_cohorts.csv"
    try:
        with file.open(newline="",encoding="utf-8") as stream:
            return {row["id"] for row in csv.DictReader(stream) if row["cohort"]=="completed"}
    except (OSError,KeyError):
        return None


def build_comparisons(results,seeds):
    comparisons=[]
    for seed in seeds:
        baseline=next((r for r in results if r["seed"]==seed and r["strategy"]=="baseline"),None)
        for candidate in (r for r in results if r["seed"]==seed and r["strategy"]!="baseline"):
            valid=bool(baseline and baseline["comparisonEligible"] and candidate["comparisonEligible"]
                       and baseline["scenarioHash"]==candidate["scenarioHash"]
                       and baseline["expectedObservationSeconds"]==candidate["expectedObservationSeconds"])
            before_ids,after_ids=completed_ids(baseline),completed_ids(candidate)
            cohort_known=before_ids is not None and after_ids is not None
            cohort_equal=cohort_known and before_ids==after_ids
            means_available=bool(baseline and baseline["completedMetricsValid"] and candidate["completedMetricsValid"])
            warning="" if cohort_equal else "Completed vehicle cohorts differ or cannot be verified. Mean differences are descriptive only, not a same-cohort treatment effect; inspect fixed-window arrivals and unfinished demand."
            row={"seed":seed,"strategy":candidate["strategy"],"pairValid":valid,
                 "baselineRunId":baseline["runId"] if baseline else "", "candidateRunId":candidate["runId"],
                 "arrivalsDifference":candidate["arrivedCount"]-baseline["arrivedCount"] if baseline else 0,
                 "unfinishedDifference":candidate["activeVehicleCount"]-baseline["activeVehicleCount"] if baseline else 0,
                 "notDepartedDifference":candidate["notDepartedCount"]-baseline["notDepartedCount"] if baseline else 0,
                 "completedMeansAvailable":means_available,"completedCohortKnown":cohort_known,
                 "completedCohortsEqual":cohort_equal,"completedMeansComparable":bool(valid and means_available and cohort_equal),
                 "durationDifference":candidate["meanCompletedDuration"]-baseline["meanCompletedDuration"] if baseline else 0,
                 "waitingDifference":candidate["meanCompletedWaiting"]-baseline["meanCompletedWaiting"] if baseline else 0,
                 "timeLossDifference":candidate["meanCompletedTimeLoss"]-baseline["meanCompletedTimeLoss"] if baseline else 0,
                 "warning":warning}
            comparisons.append(row)
    return comparisons
