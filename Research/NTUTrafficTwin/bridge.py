"""Local SUMO research bridge. One owner thread performs every TraCI operation.

No live campus feed is assumed. Inputs are public-map/synthetic research scenarios.
The HTTP server is loopback-only and never starts SUMO until an explicit command.
"""
from __future__ import annotations

import argparse
import copy
import csv
import gzip
import hashlib
import json
import logging
import math
import os
from pathlib import Path
import queue
import shutil
import signal
import socket
import subprocess
import sys
import threading
import time
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse
import uuid
import xml.etree.ElementTree as ET

SERVICE = "NTUTrafficTwin"
VERSION = "1.0"
STRATEGIES = ("baseline", "travel_time_reroute")
DEFAULT_SEED = 20261105
LOG = logging.getLogger(SERVICE)


def utc_now():
    return datetime.now(timezone.utc).isoformat()


def atomic_json(path: Path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    temp = path.with_suffix(path.suffix + ".tmp")
    temp.write_text(json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")
    os.replace(temp, path)


def finite(value, default=0.0):
    value = float(value)
    return value if math.isfinite(value) else default


def discover_sumo():
    candidates = [shutil.which("sumo")]
    if os.environ.get("SUMO_HOME"):
        candidates.append(str(Path(os.environ["SUMO_HOME"]) / "bin" / "sumo.exe"))
    candidates += [r"D:\Program Files (x86)\Eclipse\Sumo\bin\sumo.exe",
                   r"C:\Program Files (x86)\Eclipse\Sumo\bin\sumo.exe"]
    for candidate in candidates:
        if candidate and Path(candidate).is_file():
            binary = Path(candidate).resolve()
            tools = binary.parent.parent / "tools"
            if (tools / "traci").is_dir():
                return binary, tools
    return None, None


SUMO_BINARY, SUMO_TOOLS = discover_sumo()
if SUMO_TOOLS:
    sys.path.insert(0, str(SUMO_TOOLS))


def discover_sumo_gui(binary):
    if binary is None:
        return None
    gui = binary.with_name("sumo-gui.exe" if binary.suffix.lower() == ".exe" else "sumo-gui")
    return gui if gui.is_file() else None


# Optional official GUI. It is driven by the same TraCI steps as the Unity workbench.
SUMO_GUI_BINARY = discover_sumo_gui(SUMO_BINARY)
GUI_VIEW = "View #0"


def file_hash(path: Path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def files_hash(paths):
    digest = hashlib.sha256()
    for path in paths:
        digest.update(path.name.encode("utf-8"))
        digest.update(file_hash(path).encode("ascii"))
    return digest.hexdigest()


def xml_value(root, path, default=""):
    item = root.find(path)
    return item.get("value", default) if item is not None else default


def demand_count(paths):
    total, known, last_depart, first_depart = 0, True, 0.0, math.inf
    for path in paths:
        for _, item in ET.iterparse(path, events=("end",)):
            if item.tag in ("vehicle", "trip"):
                total += 1
                depart = item.get("depart", "0")
                try:
                    last_depart = max(last_depart, float(depart))
                    first_depart = min(first_depart, float(depart))
                except ValueError:
                    known = False
            elif item.tag == "flow":
                if "number" in item.attrib:
                    total += int(item.get("number"))
                else:
                    known = False
                last_depart = max(last_depart, float(item.get("end", "0")))
                first_depart = min(first_depart, float(item.get("begin", "0")))
            item.clear()
    return total, known, last_depart, first_depart


class ScenarioStore:
    def __init__(self, workspace):
        self.workspace = Path(workspace).resolve()
        self.folder = self.workspace / "scenarios"
        self.network_cache = {}
        self.scenario_cache = {}

    def list(self):
        result = []
        if not self.folder.is_dir():
            return result
        for path in sorted(self.folder.glob("*.sumocfg")):
            try:
                result.append(self.load(path.stem))
            except (OSError, ValueError, ET.ParseError) as error:
                LOG.warning("Invalid scenario %s: %s", path, error)
        return result

    def load(self, scenario_id):
        if not isinstance(scenario_id, str) or not scenario_id or any(c not in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-" for c in scenario_id):
            raise ValueError("scenarioId must identify a local scenario")
        config = (self.folder / (scenario_id + ".sumocfg")).resolve()
        if config.parent != self.folder or not config.is_file():
            raise ValueError("Unknown scenarioId: " + scenario_id)
        stamp = config.stat().st_mtime_ns
        cached = self.scenario_cache.get(scenario_id)
        if cached and cached[0] == stamp and all(Path(x[0]).stat().st_mtime_ns == x[1] for x in cached[2]):
            return copy.deepcopy(cached[1])
        root = ET.parse(config).getroot()
        net = (config.parent / xml_value(root, "input/net-file")).resolve()
        routes = [(config.parent / x.strip()).resolve() for x in xml_value(root, "input/route-files").split(",") if x.strip()]
        additions = [(config.parent / x.strip()).resolve() for x in xml_value(root, "input/additional-files").split(",") if x.strip()]
        for path in [net] + routes + additions:
            if not path.is_file() or not path.is_relative_to(self.workspace):
                raise ValueError("Scenario input missing or outside research workspace: " + str(path))
        planned, known, demand_end, demand_begin = demand_count(routes)
        begin = float(xml_value(root, "time/begin", "0"))
        end = float(xml_value(root, "time/end", "1200"))
        step = float(xml_value(root, "time/step-length", "1"))
        if not (0 <= begin < end and 0.05 <= step <= 10):
            raise ValueError("Invalid scenario timing")
        if planned and (demand_begin < begin or demand_end >= end):
            raise ValueError("All planned departures must fall within the observation window; extend end to allow clearance")
        if abs((end-begin)/step-round((end-begin)/step)) > 1e-6:
            raise ValueError("Observation duration must be a whole number of simulation steps")
        names = {"daily": "日常合成需求", "peak": "高峰合成需求", "event": "活动场景与共同瓶颈"}
        info = {"id": scenario_id, "name": names.get(scenario_id, scenario_id),
                "description": "公开路网与合成交通需求；研究仿真，不代表校园实况。",
                "duration": end - begin, "begin": begin, "end": end, "stepLength": step,
                "configFile": str(config), "netFile": str(net), "demandFiles": [str(p) for p in routes],
                "additionalFiles": [str(p) for p in additions], "plannedDemandCount": planned,
                "plannedDemandKnown": known, "demandEnd": demand_end,
                "networkHash": file_hash(net), "demandHash": files_hash(routes),
                "scenarioHash": files_hash([config, net] + routes + additions),
                "defaultSeed": DEFAULT_SEED, "strategies": list(STRATEGIES)}
        self.scenario_cache[scenario_id] = (stamp, info, [(str(p), p.stat().st_mtime_ns) for p in [net] + routes + additions])
        return copy.deepcopy(info)

    def network(self, scenario_id):
        scenario = self.load(scenario_id)
        key = scenario["networkHash"]
        if key in self.network_cache:
            return copy.deepcopy(self.network_cache[key])
        root = ET.parse(scenario["netFile"]).getroot()
        location = root.find("location")
        offset = [float(x) for x in location.get("netOffset", "0,0").split(",")] if location is not None else [0, 0]
        bounds = [float(x) for x in location.get("convBoundary", "0,0,0,0").split(",")] if location is not None else [0]*4
        edges, junctions = [], []
        for item in root.findall("edge"):
            if item.get("function") == "internal" or item.get("id", "").startswith(":"):
                continue
            lane = item.find("lane")
            if lane is None:
                continue
            shape = lane.get("shape", item.get("shape", ""))
            points = [{"x": float(p.split(",")[0]), "y": float(p.split(",")[1])} for p in shape.split()]
            edges.append({"id": item.get("id"), "fromNode": item.get("from", ""), "toNode": item.get("to", ""),
                          "length": float(lane.get("length", "0")), "speedLimit": float(lane.get("speed", "0")), "points": points})
        for item in root.findall("junction"):
            if item.get("type") != "internal":
                junctions.append({"id": item.get("id"), "x": float(item.get("x", "0")), "y": float(item.get("y", "0")), "type": item.get("type", "")})
        result = {"ok": True, "networkId": key, "netOffsetX": offset[0], "netOffsetY": offset[1],
                  "minX": bounds[0], "minY": bounds[1], "maxX": bounds[2], "maxY": bounds[3],
                  "sourceNotice": "SUMO研究网络坐标与参数，非校园实测路况或驾驶导航。",
                  "edges": edges, "junctions": junctions}
        self.network_cache[key] = result
        return copy.deepcopy(result)


class CommandError(Exception):
    def __init__(self, message, status=400):
        super().__init__(message)
        self.status = status


class Command:
    def __init__(self, body):
        self.body, self.event, self.result = body, threading.Event(), None
        self.started = False


class Bridge:
    def __init__(self, workspace):
        self.workspace = Path(workspace).resolve()
        self.scenarios = ScenarioStore(self.workspace)
        self.runs = self.workspace / "runs"
        self.runs.mkdir(parents=True, exist_ok=True)
        self.lock = threading.Lock()
        self.commands = queue.Queue(maxsize=64)
        self.shutdown_requested = threading.Event()
        self.worker_exit = threading.Event()
        self.state = self.idle_state()
        self.connection = self.process = self.run_dir = None
        self.metadata = {}
        self.files = []
        self.metrics_writer = self.trajectory = self.events_stream = None
        self.strategy_attempts = self.strategy_changes = 0
        self.next_strategy_at = 30.0
        self.next_trajectory_at = 0.0
        self.last_options = {"scenarioId": "daily", "seed": DEFAULT_SEED, "strategy": "baseline", "speedMultiplier": 1.0}
        self.edge_ids = []
        self.gui_frames = self.gui_frames_log = None
        self.start_wall = self.next_step_wall = 0.0
        self.thread = threading.Thread(target=self._owner_loop, name="SUMO-owner", daemon=False)
        self.thread.start()

    @staticmethod
    def idle_state():
        return {"ok": True, "status": "idle", "message": "尚未启动SUMO；仅使用公开/合成研究输入。", "revision": 0,
                "pair": None,
                "runId": "", "scenarioId": "", "strategy": "baseline", "seed": DEFAULT_SEED,
                "speedMultiplier": 1.0, "stepLength": 1.0, "simulationTime": 0.0, "stepIndex": 0,
                "wallElapsedSeconds": 0.0, "plannedDemandCount": 0, "plannedDemandKnown": False,
                "departedCount": 0, "arrivedCount": 0, "activeVehicleCount": 0, "notDepartedCount": 0,
                "pendingInsertionCount": 0, "teleportStartedCount": 0, "collidingVehicleEvents": 0,
                "meanSpeed": 0.0, "currentMeanWaitingSeconds": 0.0, "activeAccumulatedWaitingSeconds": 0.0,
                "vehicles": [], "signals": [], "edges": [], "sumoPid": 0, "sumoGui": False}

    def snapshot(self):
        with self.lock:
            result = copy.deepcopy(self.state)
        if self.start_wall and result["runId"] and result["status"] in ("starting", "running", "paused"):
            result["wallElapsedSeconds"] = round(time.monotonic() - self.start_wall, 3)
        return result

    def publish(self, **changes):
        with self.lock:
            self.state.update(changes)
            self.state["revision"] += 1

    def command(self, body, timeout=30):
        if not isinstance(body, dict):
            raise CommandError("JSON body must be an object")
        if self.worker_exit.is_set():
            raise CommandError("Bridge is shutting down", 409)
        command = Command(body)
        try:
            self.commands.put_nowait(command)
        except queue.Full:
            raise CommandError("Command queue is full", 429)
        if not command.event.wait(timeout):
            # The state tells the client whether a timed-out start already took effect.
            raise CommandError("Command pending; inspect /api/state before retrying", 504)
        return command.result

    def _owner_loop(self):
        try:
            while not self.worker_exit.is_set():
                running = self.state["status"] == "running"
                timeout = max(0, min(0.1, self.next_step_wall-time.monotonic())) if running else 0.1
                try:
                    command = self.commands.get(timeout=timeout)
                except queue.Empty:
                    command = None
                if command:
                    command.started = True
                    try:
                        message = self._dispatch(command.body)
                        command.result = (200, {"ok": True, "error": "", "message": message, "state": self.snapshot()})
                    except CommandError as error:
                        command.result = (error.status, {"ok": False, "error": str(error), "message": str(error), "state": self.snapshot()})
                    except Exception as error:
                        LOG.exception("Command failed")
                        self._finish("error", str(error))
                        command.result = (500, {"ok": False, "error": str(error), "message": "实验失败，已释放本次SUMO实例。", "state": self.snapshot()})
                    finally:
                        command.event.set()
                if self.state["status"] == "running" and time.monotonic() >= self.next_step_wall:
                    try:
                        self._step()
                        interval = self.state["stepLength"] / self.state["speedMultiplier"]
                        if self.state.get("sumoGui"):
                            # Leave the official GUI time to draw between steps, even at high multipliers.
                            interval = max(interval, 0.03)
                        now = time.monotonic()
                        pair = self.state["pair"]
                        if pair is not None and pair["status"] == "running":
                            self.next_step_wall = max(now, self.next_step_wall + interval)
                        else:
                            self.next_step_wall = now + interval
                    except Exception as error:
                        LOG.exception("SUMO step failed")
                        self._finish("error", str(error))
        finally:
            self._finish("stopped", "Bridge owner thread exiting")
            while not self.commands.empty():
                command = self.commands.get_nowait()
                command.result = (409, {"ok": False, "error": "Bridge shutting down", "message": "Bridge shutting down", "state": self.snapshot()})
                command.event.set()

    def _dispatch(self, body):
        action = str(body.get("action", ""))
        active = self.connection is not None
        pair = self.state["pair"]
        pairing = pair is not None and pair["status"] == "running"
        if action == "pair_start":
            if active or pairing:
                raise CommandError("当前实验结束后才可启动策略配对", 409)
            self._start_pair(body)
            return "已启动同种子策略配对"
        if action == "pair_cancel":
            if not pairing or body.get("pairId") != pair["id"]:
                raise CommandError("配对已结束，或编号与当前配对不一致", 409)
            self.publish(pair={**pair, "status": "cancelled", "message": "配对已取消，已产生的单次结果保留"})
            self._finish("stopped", "配对取消，单次结果按实际观察窗口保存")
            return "配对已取消，单次结果已保存"
        if pairing and action != "shutdown":
            raise CommandError("策略配对进行中；如需停止，请取消当前配对", 409)
        if action == "start":
            if active:
                raise CommandError("An experiment is already active; stop/reset before starting another", 409)
            self._start(body)
            return "SUMO实验已启动"
        if action == "pause":
            if not active:
                raise CommandError("No active experiment", 409)
            self.publish(status="paused", message="实验已暂停")
        elif action == "resume":
            if not active:
                raise CommandError("No active experiment", 409)
            self.next_step_wall = time.monotonic()
            self.publish(status="running", message="实验运行中")
        elif action == "step":
            if not active or self.state["status"] != "paused":
                raise CommandError("Single-step requires a paused active experiment", 409)
            steps = self._integer(body.get("steps", 1), 1, 100, "steps")
            for _ in range(steps):
                if self.connection is None:
                    break
                self._step()
        elif action == "stop":
            self._finish("stopped", "用户停止实验；结果按实际观察窗口保存")
        elif action == "reset":
            options = dict(self.last_options)
            options.update({k: v for k, v in body.items() if k != "action"})
            # Validate the new settings before changing the active run.
            self._options(options)
            self._finish("stopped", "重置实验；旧run结果保留")
            self._start(options)
        elif action == "gui_focus":
            if not active or not self.state.get("sumoGui"):
                raise CommandError("本次实验未开启 SUMO 界面", 409)
            try:
                message = self._gui_focus(str(body.get("vehicleId") or ""))
            except Exception as error:
                raise CommandError("SUMO 界面跟踪未完成：" + str(error), 409)
            self._event("command", {"action": action})
            return message
        elif action == "speed":
            speed = self._speed(body.get("speedMultiplier", 1))
            self.last_options["speedMultiplier"] = speed
            self.publish(speedMultiplier=speed)
            self.next_step_wall = time.monotonic()
        elif action == "strategy":
            if active:
                raise CommandError("Change strategy with reset to preserve a separate comparable run", 409)
            strategy = self._strategy(body.get("strategy", "baseline"))
            self.last_options["strategy"] = strategy
            self.publish(strategy=strategy)
        elif action == "shutdown":
            self._finish("stopped", "Owned bridge shutting down")
            self.shutdown_requested.set()
            self.worker_exit.set()
        else:
            raise CommandError("Unknown action")
        self._event("command", {"action": action})
        return self.state["message"]

    @staticmethod
    def _integer(value, low, high, name):
        if isinstance(value, bool) or not isinstance(value, (int, float)) or not low <= value <= high or int(value) != value:
            raise CommandError(f"{name} must be an integer between {low} and {high}")
        return int(value)

    @staticmethod
    def _speed(value):
        if isinstance(value, bool) or not isinstance(value, (int, float)) or not 0.1 <= value <= 100:
            raise CommandError("speedMultiplier must be between 0.1 and 100")
        return float(value)

    @staticmethod
    def _strategy(value):
        if value not in STRATEGIES:
            raise CommandError("Unknown strategy; use baseline or travel_time_reroute")
        return value

    def _options(self, body):
        scenario_id = body.get("scenarioId") or self.last_options["scenarioId"]
        try:
            scenario = self.scenarios.load(scenario_id)
        except (ValueError, OSError, ET.ParseError) as error:
            raise CommandError(str(error))
        try:
            interval = float(body.get("trajectoryInterval", 5))
        except (TypeError, ValueError, OverflowError) as error:
            raise CommandError("trajectoryInterval must be 0.2 to 60 seconds") from error
        if not 0.2 <= interval <= 60:
            raise CommandError("trajectoryInterval must be 0.2 to 60 seconds")
        result = {"scenarioId": scenario_id, "seed": self._integer(body.get("seed", self.last_options["seed"]), 0, 2147483647, "seed"),
                  "strategy": self._strategy(body.get("strategy", self.last_options["strategy"])),
                  "speedMultiplier": self._speed(body.get("speedMultiplier", self.last_options["speedMultiplier"])),
                  "recordTrajectories": body.get("recordTrajectories", False) is True,
                  "startPaused": body.get("startPaused", False) is True,
                  "sumoGui": body.get("sumoGui", False) is True,
                  "trajectoryInterval": interval}
        return result, scenario

    def _start_pair(self, body):
        options, scenario = self._options({**body, "strategy": "baseline", "speedMultiplier": 100, "startPaused": False})
        if SUMO_BINARY is None:
            raise CommandError("SUMO installation was not found", 503)
        pair = {"id": datetime.now().strftime("%Y%m%d_%H%M%S") + "_" + uuid.uuid4().hex[:8],
                "status": "running", "phase": "baseline", "scenarioId": scenario["id"],
                "seed": options["seed"], "scenarioHash": scenario["scenarioHash"], "recordTrajectories": options["recordTrajectories"],
                "observationStart": scenario["begin"], "observationSeconds": scenario["duration"],
                "message": "固定路径运行中", "baseline": None, "candidate": None, "comparison": None, "reportDirectory": ""}
        self.publish(pair=pair)
        try:
            self._start(options, required_hash=pair["scenarioHash"])
        except CommandError:
            self.publish(pair={**pair, "status": "failed", "message": "启动前输入发生变化，请重新发起配对"})
            raise
        except Exception:
            if self.run_dir is None:
                self.publish(pair={**pair, "status": "failed", "message": "配对未能启动"})
            raise

    def _start(self, body, required_hash=None):
        if SUMO_BINARY is None:
            raise CommandError("SUMO installation was not found", 503)
        import traci
        options, scenario = self._options(body)
        if required_hash is not None and scenario["scenarioHash"] != required_hash:
            raise CommandError("配对期间场景输入发生变化", 409)
        if options["sumoGui"] and SUMO_GUI_BINARY is None:
            raise CommandError("未找到 sumo-gui，请确认 SUMO 安装目录 bin 中包含 sumo-gui", 503)
        run_id = datetime.now().strftime("%Y%m%d_%H%M%S") + "_" + options["scenarioId"] + "_" + options["strategy"] + "_" + str(options["seed"]) + "_" + uuid.uuid4().hex[:6]
        self.run_dir = self.runs / run_id
        self.run_dir.mkdir()
        self.last_options = options
        self.start_wall = time.monotonic()
        self.strategy_attempts = self.strategy_changes = 0
        self.next_strategy_at = scenario["begin"] + 30
        self.next_trajectory_at = scenario["begin"]
        with self.lock:
            revision = self.state["revision"]
            pair = self.state["pair"]
            self.state = self.idle_state()
            self.state.update(revision=revision+1, pair=pair, status="starting", runId=run_id, scenarioId=options["scenarioId"],
                              strategy=options["strategy"], seed=options["seed"], speedMultiplier=options["speedMultiplier"],
                              stepLength=scenario["stepLength"], simulationTime=scenario["begin"], plannedDemandCount=scenario["plannedDemandCount"],
                              plannedDemandKnown=scenario["plannedDemandKnown"], notDepartedCount=scenario["plannedDemandCount"],
                              sumoGui=options["sumoGui"])
        self.metadata = {"service": SERVICE, "version": VERSION, "runId": run_id, **options,
                         "startedAt": utc_now(), "endedAt": "", "status": "starting", "sourceNotice": "公开路网与合成需求，不是校方实时交通。",
                         "scenario": scenario, "observationStart": scenario["begin"], "plannedEnd": scenario["end"],
                         "expectedSimulationEnd": scenario["end"], "plannedDepartureWindowStart": scenario["begin"],
                         "plannedDepartureWindowEnd": scenario["demandEnd"],
                         "plannedDemandCount": scenario["plannedDemandCount"], "plannedDemandKnown": scenario["plannedDemandKnown"],
                         "networkHash": scenario["networkHash"], "demandHash": scenario["demandHash"], "scenarioHash": scenario["scenarioHash"],
                         "pythonExecutable": sys.executable, "pythonVersion": sys.version, "sumoBinary": str(SUMO_BINARY),
                         "strategyIntervalSeconds": 30, "trajectorySampleIntervalSeconds": options["trajectoryInterval"] if options["recordTrajectories"] else 0,
                         "metricsNote": "Live waiting metrics describe active vehicles. Completed-trip metrics are aggregated separately from tripinfo.xml."}
        # Archive small config and input fingerprints; scenario files themselves are immutable inputs.
        shutil.copy2(scenario["configFile"], self.run_dir / "source.sumocfg")
        replay_config = self._archive_inputs(scenario, required_hash)
        atomic_json(self.run_dir / "manifest.json", self.metadata)
        self.metrics_stream = (self.run_dir / "metrics.csv").open("w", newline="", encoding="utf-8")
        self.files.append(self.metrics_stream)
        fields = ["simulationTime", "stepIndex", "activeVehicleCount", "departedCount", "arrivedCount", "notDepartedCount",
                  "pendingInsertionCount", "meanSpeed", "currentMeanWaitingSeconds", "activeAccumulatedWaitingSeconds",
                  "teleportStartedCount", "collidingVehicleEvents"]
        self.metrics_writer = csv.DictWriter(self.metrics_stream, fieldnames=fields, extrasaction="ignore")
        self.metrics_writer.writeheader()
        self.events_stream = (self.run_dir / "events.jsonl").open("w", encoding="utf-8")
        self.files.append(self.events_stream)
        if options["recordTrajectories"]:
            self.trajectory = gzip.open(self.run_dir / "trajectory.jsonl.gz", "wt", encoding="utf-8")
            self.files.append(self.trajectory)
        output = (self.run_dir / "sumo-console.log").open("w", encoding="utf-8")
        self.files.append(output)
        with socket.socket() as probe:
            probe.bind(("127.0.0.1", 0))
            port = probe.getsockname()[1]
        args = [str(SUMO_BINARY), "-c", str(replay_config), "--seed", str(options["seed"]), "--remote-port", str(port),
                "--step-length", str(scenario["stepLength"]), "--begin", str(scenario["begin"]), "--end", str(scenario["end"]),
                "--tripinfo-output", str(self.run_dir / "tripinfo.xml"), "--tripinfo-output.write-unfinished", "true",
                "--summary-output", str(self.run_dir / "summary.xml"), "--statistic-output", str(self.run_dir / "statistics.xml"),
                "--waiting-time-memory", "86400", "--device.rerouting.probability", "0", "--no-step-log", "true",
                "--duration-log.disable", "true", "--log", str(self.run_dir / "sumo.log")]
        if options["sumoGui"]:
            # The GUI starts immediately and closes with the run; stepping stays with this owner thread.
            args[0] = str(SUMO_GUI_BINARY)
            args += ["--start", "true", "--quit-on-end", "true", "--delay", "0",
                     "--window-size", "1180,780", "--window-pos", "40,60"]
            view = self.workspace / "scenarios" / "sumo-gui-view.xml"
            if view.is_file():
                args += ["--gui-settings-file", str(view)]
        self.metadata["sumoArguments"] = args
        atomic_json(self.run_dir / "manifest.json", self.metadata)
        flags = subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0
        child_env = os.environ.copy()
        child_env["SUMO_HOME"] = str(SUMO_BINARY.parent.parent)
        projection = SUMO_BINARY.parent.parent / "share" / "proj"
        if projection.is_dir():
            child_env["PROJ_LIB"] = child_env["PROJ_DATA"] = str(projection)
        self.process = subprocess.Popen(args, cwd=str(self.workspace), env=child_env, stdout=output, stderr=subprocess.STDOUT, creationflags=flags)
        self.publish(sumoPid=self.process.pid)
        self.connection = traci.connect(port=port, host="127.0.0.1", numRetries=150 if options["sumoGui"] else 30,
                                        proc=self.process, waitBetweenRetries=0.1)
        # TraCI has no public timeout setter; constrain its owned local socket so a
        # failed child cannot prevent shutdown indefinitely.
        self.connection._socket.settimeout(5)
        self.metadata["sumoVersion"] = str(self.connection.getVersion()[1])
        self.edge_ids = [x for x in self.connection.edge.getIDList() if not x.startswith(":")]
        import traci.constants as tc
        for edge_id in self.edge_ids:
            self.connection.edge.subscribe(edge_id, (tc.LAST_STEP_VEHICLE_NUMBER, tc.LAST_STEP_MEAN_SPEED,
                                                      tc.LAST_STEP_OCCUPANCY, tc.VAR_CURRENT_TRAVELTIME))
        for signal_id in self.connection.trafficlight.getIDList():
            self.connection.trafficlight.subscribe(signal_id, (tc.TL_CURRENT_PHASE, tc.TL_RED_YELLOW_GREEN_STATE, tc.TL_NEXT_SWITCH))
        self.gui_frames = self.gui_frames_log = None
        if options["sumoGui"]:
            self._frame_gui()
            frames = os.environ.get("NTU_SUMO_GUI_FRAMES", "").strip()
            if frames:
                # Recording aid only: per-step GUI screenshots while <folder>/capture.on exists.
                self.gui_frames = Path(frames) / run_id
                self.gui_frames.mkdir(parents=True, exist_ok=True)
                self.gui_frames_log = (self.gui_frames / "frames.csv").open("w", encoding="utf-8", newline="")
                self.gui_frames_log.write("file,simulationTime,wallTime\n")
                self.files.append(self.gui_frames_log)
        self.publish(status="paused" if options["startPaused"] else "running", message="SUMO真实仿真 · 公开/合成输入")
        self.next_step_wall = time.monotonic()
        self._event("started", {"strategy": options["strategy"], "seed": options["seed"]})

    def _frame_gui(self):
        """Show the whole network in the GUI, rotated like the workbench overview."""
        connection = self.connection
        try:
            connection.gui.setAngle(GUI_VIEW, 180)
        except Exception as error:
            LOG.info("SUMO GUI rotation unavailable: %s", error)
        try:
            (xmin, ymin), (xmax, ymax) = connection.simulation.getNetBoundary()
            margin = 0.03 * (xmax - xmin)
            connection.gui.setBoundary(GUI_VIEW, xmin - margin, ymin - margin, xmax + margin, ymax + margin)
        except Exception as error:
            LOG.warning("SUMO GUI framing failed: %s", error)

    def _gui_focus(self, vehicle_id):
        connection = self.connection
        if vehicle_id and vehicle_id in connection.vehicle.getIDList():
            connection.gui.trackVehicle(GUI_VIEW, vehicle_id)
            connection.gui.setZoom(GUI_VIEW, 1800)
            return "SUMO 界面正在跟踪同一车辆"
        connection.gui.trackVehicle(GUI_VIEW, "")
        self._frame_gui()
        return "SUMO 界面已恢复全网视图"

    def _archive_inputs(self, scenario, required_hash=None):
        archive = self.workspace / "inputs"
        archive.mkdir(exist_ok=True)
        source = self.run_dir / "source.sumocfg"
        root = ET.parse(source)
        signature = hashlib.sha256()
        if required_hash is not None:
            signature.update(Path(scenario["configFile"]).name.encode("utf-8"))
            signature.update(file_hash(source).encode("ascii"))
        entries = []
        groups = [("input/net-file", [scenario["netFile"]]), ("input/route-files", scenario["demandFiles"]),
                  ("input/additional-files", scenario["additionalFiles"])]
        for selector, files in groups:
            archived = []
            for original in files:
                original = Path(original)
                digest = file_hash(original)
                target = archive / (digest + "_" + original.name)
                if not target.is_file():
                    temporary = target.with_name(target.name + "." + uuid.uuid4().hex + ".tmp")
                    shutil.copy2(original, temporary)
                    os.replace(temporary, target)
                if required_hash is not None:
                    signature.update(original.name.encode("utf-8"))
                    signature.update(file_hash(target).encode("ascii"))
                archived.append(os.path.relpath(target, self.run_dir).replace("\\", "/"))
                entries.append({"originalPath": str(original), "sha256": digest, "archivePath": str(target)})
            element = root.find(selector)
            if element is not None:
                element.set("value", ",".join(archived))
        if required_hash is not None and signature.hexdigest() != required_hash:
            raise RuntimeError("归档输入与配对起始指纹不符")
        target = self.run_dir / "replay.sumocfg"
        random_options = root.find("random_number")
        if random_options is None:
            random_options = ET.SubElement(root.getroot(), "random_number")
        seed = random_options.find("seed")
        if seed is None:
            seed = ET.SubElement(random_options, "seed")
        seed.set("value", str(self.last_options["seed"]))
        root.write(target, encoding="utf-8", xml_declaration=True)
        self.metadata["inputArchive"] = entries
        return target

    def _step(self):
        import traci.constants as tc
        connection = self.connection
        if connection is None:
            return
        if self.state["strategy"] == "travel_time_reroute" and self.state["simulationTime"] >= self.next_strategy_at:
            attempted = changed = 0
            for vehicle_id in connection.vehicle.getIDList():
                old_route = connection.vehicle.getRoute(vehicle_id)
                connection.vehicle.rerouteTraveltime(vehicle_id, currentTravelTimes=True)
                attempted += 1
                changed += old_route != connection.vehicle.getRoute(vehicle_id)
            self.strategy_attempts += attempted
            self.strategy_changes += changed
            self._event("strategy_decision", {"attempted": attempted, "routeChanges": changed})
            self.next_strategy_at += 30
        frame = None
        if self.gui_frames is not None and (self.gui_frames.parent / "capture.on").exists():
            frame = "%06d.png" % (self.state["stepIndex"] + 1)
            try:
                connection.gui.screenshot(GUI_VIEW, str(self.gui_frames / frame), 1280, 720)
            except Exception as error:
                LOG.warning("SUMO GUI screenshot failed: %s", error)
                frame = None
        connection.simulationStep()
        sim_time = finite(connection.simulation.getTime())
        if frame is not None:
            self.gui_frames_log.write("%s,%.3f,%.3f\n" % (frame, sim_time, time.time()))
            self.gui_frames_log.flush()
        departed_ids = connection.simulation.getDepartedIDList()
        for vehicle_id in departed_ids:
            connection.vehicle.subscribe(vehicle_id, (tc.VAR_POSITION, tc.VAR_ANGLE, tc.VAR_SPEED, tc.VAR_WAITING_TIME,
                                                      tc.VAR_ACCUMULATED_WAITING_TIME, tc.VAR_LANE_ID, tc.VAR_ROAD_ID, tc.VAR_TYPE))
        vehicles = []
        # Subscription values are returned with simulationStep in one message; avoid
        # thousands of synchronous socket round-trips for every frame.
        for vehicle_id, values in connection.vehicle.getAllSubscriptionResults().items():
            x, y = values[tc.VAR_POSITION]
            vehicles.append({"id": vehicle_id, "x": finite(x), "y": finite(y), "angle": finite(values[tc.VAR_ANGLE]),
                             "speed": finite(values[tc.VAR_SPEED]), "waitingTime": finite(values[tc.VAR_WAITING_TIME]),
                             "accumulatedWaitingTime": finite(values[tc.VAR_ACCUMULATED_WAITING_TIME]),
                             "laneId": values[tc.VAR_LANE_ID], "roadId": values[tc.VAR_ROAD_ID], "typeId": values[tc.VAR_TYPE]})
        signals = [{"id": item, "phase": values[tc.TL_CURRENT_PHASE], "state": values[tc.TL_RED_YELLOW_GREEN_STATE],
                    "remaining": max(0, finite(values[tc.TL_NEXT_SWITCH])-sim_time)}
                   for item, values in connection.trafficlight.getAllSubscriptionResults().items()]
        edges = [{"id": item, "vehicleCount": values[tc.LAST_STEP_VEHICLE_NUMBER],
                  "meanSpeed": finite(values[tc.LAST_STEP_MEAN_SPEED]), "occupancy": finite(values[tc.LAST_STEP_OCCUPANCY]),
                  "travelTime": finite(values[tc.VAR_CURRENT_TRAVELTIME])}
                 for item, values in connection.edge.getAllSubscriptionResults().items()]
        departed = self.state["departedCount"] + len(departed_ids)
        arrived = self.state["arrivedCount"] + connection.simulation.getArrivedNumber()
        try:
            pending = len(connection.simulation.getPendingVehicles())
        except AttributeError:
            pending = -1
        self.publish(simulationTime=sim_time, stepIndex=self.state["stepIndex"]+1, vehicles=vehicles, signals=signals, edges=edges,
                     activeVehicleCount=len(vehicles), departedCount=departed, arrivedCount=arrived,
                     notDepartedCount=max(0, self.state["plannedDemandCount"]-departed) if self.state["plannedDemandKnown"] else -1,
                     pendingInsertionCount=pending, meanSpeed=sum(x["speed"] for x in vehicles)/len(vehicles) if vehicles else 0,
                     currentMeanWaitingSeconds=sum(x["waitingTime"] for x in vehicles)/len(vehicles) if vehicles else 0,
                     activeAccumulatedWaitingSeconds=sum(x["accumulatedWaitingTime"] for x in vehicles),
                     teleportStartedCount=self.state["teleportStartedCount"]+connection.simulation.getStartingTeleportNumber(),
                     collidingVehicleEvents=self.state["collidingVehicleEvents"]+connection.simulation.getCollidingVehiclesNumber())
        self.metrics_writer.writerow(self.state)
        if self.state["stepIndex"] % 10 == 0:
            self.metrics_stream.flush()
        if self.trajectory and sim_time >= self.next_trajectory_at:
            self.trajectory.write(json.dumps({"simulationTime": sim_time, "vehicles": vehicles}, ensure_ascii=False, allow_nan=False)+"\n")
            self.next_trajectory_at = sim_time + self.last_options["trajectoryInterval"]
        # Keep the same observation horizon even if all vehicles arrive early.
        if sim_time >= self.metadata["plannedEnd"]-1e-7:
            self._finish("completed", "固定观察时段完成；未完成车辆在结果中单列")

    def _event(self, event, detail):
        if self.events_stream:
            self.events_stream.write(json.dumps({"event": event, "simulationTime": self.state["simulationTime"], "at": utc_now(), "detail": detail}, ensure_ascii=False)+"\n")
            self.events_stream.flush()

    def _finish(self, status, message):
        if self.run_dir is None:
            return
        self._event("finished", {"status": status, "message": message})
        # Only this Popen handle belongs to us. Never enumerate/terminate by process name.
        connection, process = self.connection, self.process
        self.connection = None
        if connection is not None:
            try:
                connection.close(wait=False)
            except Exception:
                LOG.exception("TraCI close failed")
        if process is not None:
            try:
                process.wait(timeout=3)
            except subprocess.TimeoutExpired:
                process.terminate()
                try:
                    process.wait(timeout=2)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait(timeout=2)
            finally:
                self.process = None
        self.publish(status=status, message=message, sumoPid=0,
                     wallElapsedSeconds=round(time.monotonic()-self.start_wall, 3) if self.start_wall else 0)
        for stream in self.files:
            try:
                stream.close()
            except Exception:
                LOG.exception("Result stream close failed")
        self.files.clear()
        self.events_stream = self.trajectory = self.metrics_writer = None
        self.gui_frames = self.gui_frames_log = None
        snapshot = self.snapshot()
        self.metadata.update({key: snapshot[key] for key in ("status", "simulationTime", "departedCount", "arrivedCount", "activeVehicleCount", "notDepartedCount", "teleportStartedCount", "collidingVehicleEvents")})
        self.metadata.update(endedAt=utc_now(), strategyRerouteAttempts=self.strategy_attempts, strategyRouteChanges=self.strategy_changes,
                             runDirectory=str(self.run_dir), wallElapsedSeconds=snapshot["wallElapsedSeconds"], observationEnd=snapshot["simulationTime"])
        atomic_json(self.run_dir / "manifest.json", self.metadata)
        atomic_json(self.run_dir / "state_final.json", snapshot)
        try:
            from metrics import summarize_run
            result = summarize_run(self.run_dir, self.metadata)
        except Exception as error:
            LOG.exception("Result aggregation unavailable")
            result = {"runId": snapshot["runId"], "scenarioId": snapshot["scenarioId"], "strategy": snapshot["strategy"], "seed": snapshot["seed"],
                      "status": status, "simulationTime": snapshot["simulationTime"], "arrivedCount": snapshot["arrivedCount"],
                      "activeVehicleCount": snapshot["activeVehicleCount"], "notDepartedCount": snapshot["notDepartedCount"],
                      "meanCompletedDuration": 0, "meanCompletedWaiting": 0, "meanCompletedTimeLoss": 0, "completedMetricsValid": False,
                      "runDirectory": str(self.run_dir), "aggregationError": str(error)}
        atomic_json(self.run_dir / "results.json", result)
        LOG.info("Run %s %s at %.1fs", snapshot["runId"], status, snapshot["simulationTime"])
        self.run_dir = None
        self._pair_run_finished(status, result)

    def _pair_run_finished(self, status, result):
        pair = self.state["pair"]
        if pair is None or pair["status"] != "running":
            return
        phase = pair["phase"]
        pair = {**pair, phase: result}
        if status != "completed" or not result.get("comparisonEligible"):
            self.publish(pair={**pair, "status": "failed", "message": "当前阶段未达到完整观察窗或质量校验要求"})
            return
        if phase == "baseline":
            self.publish(pair={**pair, "phase": "candidate", "message": "固定路径完成，旅行时间绕行运行中"})
            try:
                self._start({"scenarioId": pair["scenarioId"], "seed": pair["seed"], "strategy": "travel_time_reroute",
                             "speedMultiplier": 100, "recordTrajectories": pair["recordTrajectories"],
                             "trajectoryInterval": self.last_options["trajectoryInterval"]}, required_hash=pair["scenarioHash"])
            except CommandError:
                self.publish(pair={**self.state["pair"], "status": "failed", "message": "场景输入已变化，保留固定路径结果"})
            except Exception:
                if self.run_dir is None:
                    self.publish(pair={**self.state["pair"], "status": "failed", "message": "绕行阶段未能启动，保留固定路径结果"})
                raise
            return
        from metrics import build_comparisons
        try:
            rows = build_comparisons([pair["baseline"], pair["candidate"]], [pair["seed"]])
            report = self.workspace / "reports" / ("paired_" + pair["id"])
            atomic_json(report / "comparison.json", {"scenarioId": pair["scenarioId"], "seeds": [pair["seed"]],
                        "scenarioHash": pair["scenarioHash"], "observationStart": pair["observationStart"],
                        "observationSeconds": pair["observationSeconds"], "items": rows,
                        "baseline": pair["baseline"], "candidate": pair["candidate"],
                        "interpretation": "Compare fixed-window arrivals, active vehicles and unmet departures. Completed-trip means require matching completed-vehicle IDs."})
        except (OSError, KeyError, IndexError, ValueError):
            LOG.exception("Cannot save the paired comparison")
            self.publish(pair={**pair, "status": "failed", "message": "配对报告保存失败，两次运行的记录仍独立保留"})
            return
        comparison = rows[0]
        self.publish(pair={**pair, "status": "completed", "comparison": comparison, "reportDirectory": str(report),
                           "message": "配对报告已保存" if comparison["pairValid"] else "报告已保存，配对质量检查未通过"})

    def results(self):
        results = []
        for path in sorted(self.runs.glob("*/results.json"), key=lambda p: p.stat().st_mtime, reverse=True)[:100]:
            try:
                results.append(json.loads(path.read_text(encoding="utf-8")))
            except (OSError, ValueError):
                LOG.warning("Cannot read result %s", path)
        return results

    def close(self):
        if self.thread.is_alive() and not self.worker_exit.is_set():
            try:
                self.command({"action": "shutdown"}, timeout=10)
            except CommandError:
                self.worker_exit.set()
        self.thread.join(timeout=10)


class Handler(BaseHTTPRequestHandler):
    server_version = SERVICE + "/" + VERSION

    def log_message(self, format, *args):
        LOG.debug("HTTP " + format, *args)

    def respond(self, status, data):
        payload = json.dumps(data, ensure_ascii=False, allow_nan=False, separators=(",", ":")).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.send_header("Cache-Control", "no-store")
        self.send_header("X-Content-Type-Options", "nosniff")
        self.end_headers()
        try:
            self.wfile.write(payload)
        except (BrokenPipeError, ConnectionResetError):
            pass

    def local_request(self):
        try:
            host = urlparse("http://" + self.headers.get("Host", "")).hostname
            if host not in ("127.0.0.1", "localhost", "::1"):
                return False
            origin = self.headers.get("Origin")
            if origin:
                parsed = urlparse(origin)
                # Same local service only; arbitrary web pages cannot control a run.
                if parsed.scheme != "http" or parsed.hostname not in ("127.0.0.1", "localhost") or parsed.port != self.server.server_port:
                    return False
            return self.client_address[0] == "127.0.0.1"
        except ValueError:
            return False

    def do_GET(self):
        if not self.local_request():
            self.respond(403, {"ok": False, "error": "Local requests only"})
            return
        parsed = urlparse(self.path)
        bridge = self.server.bridge
        try:
            if parsed.path == "/api/health":
                data = {"ok": True, "service": SERVICE, "version": VERSION, "status": bridge.snapshot()["status"],
                        "bridgePid": os.getpid(), "sumoAvailable": SUMO_BINARY is not None, "sumoBinary": str(SUMO_BINARY or ""),
                        "sumoGuiAvailable": SUMO_GUI_BINARY is not None,
                        "pythonExecutable": sys.executable, "sourceNotice": "公开/合成研究数据；未接入校方实时接口。"}
            elif parsed.path == "/api/state":
                data = bridge.snapshot()
            elif parsed.path == "/api/scenarios":
                data = {"ok": True, "items": bridge.scenarios.list()}
            elif parsed.path == "/api/network":
                scenario_id = parse_qs(parsed.query).get("scenarioId", [bridge.last_options["scenarioId"]])[0]
                data = bridge.scenarios.network(scenario_id)
            elif parsed.path == "/api/results":
                data = {"ok": True, "items": bridge.results()}
            else:
                self.respond(404, {"ok": False, "error": "Unknown endpoint"})
                return
            self.respond(200, data)
        except (ValueError, OSError, ET.ParseError) as error:
            self.respond(400, {"ok": False, "error": str(error)})

    def do_POST(self):
        if not self.local_request():
            self.respond(403, {"ok": False, "error": "Local same-origin requests only"})
            return
        if urlparse(self.path).path != "/api/command":
            self.respond(404, {"ok": False, "error": "Unknown endpoint"})
            return
        if self.headers.get("Content-Type", "").split(";", 1)[0].strip().lower() != "application/json":
            self.respond(415, {"ok": False, "error": "Content-Type application/json required"})
            return
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length <= 16384:
                raise CommandError("JSON request body must be 1 to 16384 bytes", 413)
            self.connection.settimeout(5)
            body = json.loads(self.rfile.read(length))
            status, response = self.server.bridge.command(body)
            self.respond(status, response)
        except (ValueError, json.JSONDecodeError, UnicodeDecodeError) as error:
            self.respond(400, {"ok": False, "error": "Invalid JSON: " + str(error)})
        except CommandError as error:
            self.respond(error.status, {"ok": False, "error": str(error), "state": self.server.bridge.snapshot()})
        finally:
            if self.server.bridge.shutdown_requested.is_set():
                threading.Thread(target=self.server.shutdown, daemon=True).start()


def configure_logging(workspace):
    folder = Path(workspace) / "logs"
    folder.mkdir(parents=True, exist_ok=True)
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s",
                        handlers=[logging.FileHandler(folder / "bridge.log", encoding="utf-8"), logging.StreamHandler()])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=8765)
    parser.add_argument("--workspace", type=Path, default=Path(__file__).resolve().parent)
    parser.add_argument("--parent-pid", type=int, default=0, help="Gracefully stop when this owning parent exits")
    args = parser.parse_args()
    if not 1024 <= args.port <= 65535:
        parser.error("port must be 1024..65535")
    configure_logging(args.workspace)
    bridge = Bridge(args.workspace)
    try:
        server = ThreadingHTTPServer(("127.0.0.1", args.port), Handler)
    except Exception:
        bridge.close()
        raise
    server.daemon_threads = True
    server.bridge = bridge
    if args.parent_pid:
        def watch_parent():
            if os.name == "nt":
                import ctypes
                from ctypes import wintypes
                kernel = ctypes.WinDLL("kernel32", use_last_error=True)
                kernel.OpenProcess.argtypes = (wintypes.DWORD, wintypes.BOOL, wintypes.DWORD)
                kernel.OpenProcess.restype = wintypes.HANDLE
                kernel.WaitForSingleObject.argtypes = (wintypes.HANDLE, wintypes.DWORD)
                kernel.WaitForSingleObject.restype = wintypes.DWORD
                kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
                handle = kernel.OpenProcess(0x00100000, False, args.parent_pid)
                if not handle:
                    LOG.warning("Owner parent unavailable; shutting down")
                    server.shutdown()
                    return
                try:
                    while not bridge.worker_exit.is_set():
                        if kernel.WaitForSingleObject(handle, 500) == 0:
                            LOG.info("Owning parent exited; closing owned SUMO and bridge")
                            server.shutdown()
                            return
                finally:
                    kernel.CloseHandle(handle)
            else:
                while not bridge.worker_exit.wait(0.5):
                    try:
                        os.kill(args.parent_pid, 0)
                    except ProcessLookupError:
                        server.shutdown()
                        return
        threading.Thread(target=watch_parent, name="Parent-watchdog", daemon=True).start()
    def shutdown(signum, frame):
        threading.Thread(target=server.shutdown, daemon=True).start()
    signal.signal(signal.SIGINT, shutdown)
    if hasattr(signal, "SIGTERM"):
        signal.signal(signal.SIGTERM, shutdown)
    LOG.info("%s %s listening on http://127.0.0.1:%s; SUMO=%s; no simulation started", SERVICE, VERSION, args.port, SUMO_BINARY)
    try:
        server.serve_forever(poll_interval=0.2)
    finally:
        bridge.close()
        server.server_close()
        LOG.info("Owned SUMO and bridge closed")


if __name__ == "__main__":
    main()
