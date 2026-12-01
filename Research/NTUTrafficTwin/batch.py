"""Paired-seed, same-input comparisons using the exact bridge owner/TraCI implementation."""
from __future__ import annotations
import argparse
import csv
import json
from pathlib import Path
import time
from datetime import datetime
from bridge import Bridge, STRATEGIES, atomic_json, configure_logging
from metrics import build_comparisons, completed_ids


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--workspace",type=Path,default=Path(__file__).resolve().parent)
    parser.add_argument("--scenario",default="event")
    parser.add_argument("--seeds",type=int,nargs="+",default=[20261105,20261106,20261107])
    parser.add_argument("--strategies",choices=STRATEGIES,nargs="+",default=list(STRATEGIES))
    parser.add_argument("--speed",type=float,default=100)
    parser.add_argument("--timeout",type=float,default=900,help="Wall-clock timeout per run")
    args=parser.parse_args()
    if len(set(args.seeds))!=len(args.seeds):
        parser.error("seeds must be unique; duplicates would inflate the paired sample count")
    if len(set(args.strategies))!=len(args.strategies):
        parser.error("strategies must be unique")
    configure_logging(args.workspace)
    folder=args.workspace/"reports"/("paired_"+datetime.now().strftime("%Y%m%d_%H%M%S"))
    folder.mkdir(parents=True,exist_ok=True)
    bridge=Bridge(args.workspace)
    results=[]
    try:
        frozen=bridge.scenarios.load(args.scenario)
        for seed in args.seeds:
            for strategy in args.strategies:
                current=bridge.scenarios.load(args.scenario)
                if current["scenarioHash"]!=frozen["scenarioHash"]:
                    raise RuntimeError("Scenario input changed during the paired experiment")
                status,response=bridge.command({"action":"start","scenarioId":args.scenario,"seed":seed,
                                                "strategy":strategy,"speedMultiplier":args.speed,"recordTrajectories":False})
                if status!=200:
                    raise RuntimeError(response)
                run_id=response["state"]["runId"]
                print("RUN",run_id,flush=True)
                started=time.monotonic()
                while True:
                    state=bridge.snapshot()
                    if state["status"] in ("completed","stopped","error"):
                        # Final state is published before the last XML aggregation is written.
                        result_path=bridge.runs/run_id/"results.json"
                        if result_path.is_file():
                            result=json.loads(result_path.read_text(encoding="utf-8"))
                            results.append(result)
                            print("RESULT",seed,strategy,result["arrivedCount"],result["activeVehicleCount"],
                                  result["notDepartedCount"],round(result["meanCompletedDuration"],3),
                                  "eligible="+str(result["comparisonEligible"]),flush=True)
                            break
                    if time.monotonic()-started>args.timeout:
                        bridge.command({"action":"stop"})
                        raise TimeoutError("Run exceeded timeout; owned run stopped")
                    time.sleep(0.05)
                atomic_json(folder/"runs.json",{"scenario":args.scenario,"scenarioHash":frozen["scenarioHash"],"items":results})
                if result["status"]!="completed":
                    raise RuntimeError("Run did not complete: "+run_id)
    finally:
        bridge.close()
    comparisons=build_comparisons(results,args.seeds)
    atomic_json(folder/"comparison.json",{"scenarioId":args.scenario,"seeds":args.seeds,"items":comparisons,
        "interpretation":"Differences are candidate minus baseline. Completed-only means may have different censored cohorts; inspect arrivals, unfinished and not-departed counts together. No automatic claim of improvement or real-world validity."})
    if comparisons:
        with (folder/"comparison.csv").open("w",newline="",encoding="utf-8") as stream:
            writer=csv.DictWriter(stream,fieldnames=list(comparisons[0]));writer.writeheader();writer.writerows(comparisons)
    print("BATCH_REPORT",folder,flush=True)
    return 0 if all(r["pairValid"] for r in comparisons) else 2


if __name__=="__main__":
    raise SystemExit(main())
