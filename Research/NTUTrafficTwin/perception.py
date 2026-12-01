"""RGB-only stationary-camera vehicle-candidate baseline for the NTU simulator.

The input contract has RGB images, session identity and simulation timestamps only.
No SUMO IDs, vehicle positions, object masks or annotations enter this detector.
Reference subtraction detects foreground, not learned vehicle semantics. The
controlled scene contains vehicles as its moving foreground; real video requires a
separately validated detector. Tracking and counts are local to one camera/pose/run.
"""
from __future__ import annotations

import argparse
import base64
from collections import deque, OrderedDict
import csv
from dataclasses import dataclass, field
from datetime import datetime, timezone
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import logging
import math
import os
from pathlib import Path
import signal
import struct
import threading
import time
from urllib.parse import urlparse
import uuid

import cv2
import numpy as np

SERVICE = "NTUTrafficVision"
VERSION = "1.0"
ALGORITHM = "Shadow-filtered RGB reference subtraction + glazing-seeded separation + predicted Hungarian tracking"
MAX_BODY = 12 * 1024 * 1024
MAX_PIXELS = 1920 * 1080
LOG = logging.getLogger(SERVICE)


class InputError(ValueError):
    pass


def utc_now():
    return datetime.now(timezone.utc).isoformat()


def number(value, name):
    if isinstance(value, bool):
        raise InputError(name + " must be a finite number")
    try:
        value = float(value)
    except (ValueError, TypeError):
        raise InputError(name + " must be a finite number") from None
    if not math.isfinite(value):
        raise InputError(name + " must be a finite number")
    return value


def identifier(value, name):
    if not isinstance(value, (str, int)) or isinstance(value, bool):
        raise InputError(name + " must be a nonempty identifier")
    value = str(value)
    if not value or len(value) > 160 or any(ord(c) < 32 for c in value):
        raise InputError(name + " must be a nonempty identifier of at most 160 characters")
    return value


def key_of(payload):
    return tuple(identifier(payload.get(k), k) for k in ("runId", "cameraId", "epoch"))


def decode_png(encoded, width, height):
    if not isinstance(encoded, str) or len(encoded) > MAX_BODY:
        raise InputError("imageBase64 must be a bounded PNG string")
    try:
        raw = base64.b64decode(encoded, validate=True)
    except (ValueError, TypeError):
        raise InputError("Invalid base64 image") from None
    if len(raw) < 33 or raw[:8] != b"\x89PNG\r\n\x1a\n" or raw[12:16] != b"IHDR":
        raise InputError("Only PNG camera images are accepted")
    w, h = struct.unpack(">II", raw[16:24])
    if not (32 <= w <= 1920 and 32 <= h <= 1080 and w * h <= MAX_PIXELS):
        raise InputError("PNG dimensions are outside the supported image bounds")
    if w != width or h != height:
        raise InputError("Image dimensions do not match width/height")
    image = cv2.imdecode(np.frombuffer(raw, dtype=np.uint8), cv2.IMREAD_COLOR)
    if image is None or image.shape != (h, w, 3):
        raise InputError("PNG cannot be decoded as RGB")
    return image, raw


def frame_metadata(payload):
    frame = number(payload.get("frame"), "frame")
    timestamp = number(payload.get("simulationTime"), "simulationTime")
    if frame < 0 or frame != int(frame) or frame > 2**53 or timestamp < 0:
        raise InputError("frame must be a nonnegative integer; simulationTime must be nonnegative")
    return int(frame), timestamp


def json_write(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")


def hungarian(cost):
    """Minimum-cost rectangular assignment; each row gets a distinct column.

    Classical potentials/augmenting-path algorithm, O(rows^2 * cols). Caller adds
    unmatched dummy columns, so rows <= cols. No external SciPy dependency.
    """
    n = len(cost)
    if n == 0:
        return []
    m = len(cost[0])
    if n > m:
        raise ValueError("assignment requires at least as many columns as rows")
    u, v, p, way = [0.0] * (n + 1), [0.0] * (m + 1), [0] * (m + 1), [0] * (m + 1)
    for i in range(1, n + 1):
        p[0] = i
        minv, used, j0 = [math.inf] * (m + 1), [False] * (m + 1), 0
        while True:
            used[j0] = True
            i0, delta, j1 = p[j0], math.inf, 0
            for j in range(1, m + 1):
                if not used[j]:
                    current = float(cost[i0 - 1][j - 1]) - u[i0] - v[j]
                    if current < minv[j]:
                        minv[j], way[j] = current, j0
                    if minv[j] < delta:
                        delta, j1 = minv[j], j
            for j in range(m + 1):
                if used[j]:
                    u[p[j]] += delta
                    v[j] -= delta
                else:
                    minv[j] -= delta
            j0 = j1
            if p[j0] == 0:
                break
        while True:
            j1 = way[j0]
            p[j0] = p[j1]
            j0 = j1
            if j0 == 0:
                break
    answer = [-1] * n
    for j in range(1, m + 1):
        if p[j] != 0:
            answer[p[j] - 1] = j - 1
    return answer


def box_iou(a, b):
    x0, y0 = max(a[0], b[0]), max(a[1], b[1])
    x1, y1 = min(a[0] + a[2], b[0] + b[2]), min(a[1] + a[3], b[1] + b[3])
    intersection = max(0, x1 - x0) * max(0, y1 - y0)
    return intersection / max(1.0, a[2] * a[3] + b[2] * b[3] - intersection)


@dataclass
class Track:
    id: int
    box: np.ndarray
    center: np.ndarray
    colour: np.ndarray
    first_time: float
    last_time: float
    velocity: np.ndarray = field(default_factory=lambda: np.zeros(2, np.float64))
    hits: int = 1
    missed: int = 0
    stationary_seconds: float = 0.0
    side: int = 0
    crossing: str = ""
    path: deque = field(default_factory=lambda: deque(maxlen=48))


class VisionSession:
    def __init__(self, payload, output_root=None):
        self.key = key_of(payload)
        self.frame, self.timestamp = frame_metadata(payload)
        self.width = int(number(payload.get("width"), "width"))
        self.height = int(number(payload.get("height"), "height"))
        self.background, background_bytes = decode_png(payload.get("imageBase64"), self.width, self.height)
        self.line_y = number(payload.get("lineY", 0.55), "lineY")
        if not 0.1 <= self.line_y <= 0.9:
            raise InputError("lineY must be between 0.1 and 0.9")
        self.line_px = self.line_y * self.height
        self.hysteresis = max(2.0, self.height * 0.006)
        self.session_id = uuid.uuid4().hex
        self.created_utc = utc_now()
        self.tracks = []
        self.next_id = 1
        self.counts = {"down": 0, "up": 0}
        self.events = deque()
        self.processed_frames = 0
        self.first_frame_time = None
        self.last_result = None
        self.output = Path(output_root) / self.session_id if output_root else None
        self.start_payload = {k: v for k, v in payload.items() if k != "imageBase64"}
        self.background_sha256 = hashlib.sha256(background_bytes).hexdigest()
        self.last_active = time.monotonic()
        if self.output:
            self.output.mkdir(parents=True, exist_ok=False)
            (self.output / "background.png").write_bytes(background_bytes)
            json_write(self.output / "session.json", {
                "service": SERVICE, "version": VERSION, "sessionId": self.session_id,
                "createdUtc": self.created_utc, "algorithm": ALGORITHM,
                "input": self.start_payload, "backgroundSha256": self.background_sha256,
                "source": "RGB-only foreground baseline; no ground-truth IDs, masks or coordinates used for inference",
                "countDefinition": "Each confirmed image track can trigger its first horizontal-line crossing once per session; down/up are image directions, not geographic lanes.",
                "flowDefinition": "Number of first crossings in (simulationTime-60, simulationTime], not an extrapolated hourly flow.",
                "occupancyDefinition": "Accepted foreground candidate pixels divided by full camera image pixels; not calibrated road occupancy.",
                "stationaryDefinition": "Track image displacement <= max(2 px, 0.5% bbox diagonal) per simulation second for at least 3 simulation seconds; not physical speed.",
                "limits": ["Static camera and clean reference required", "Foreground is assumed to be vehicle in controlled scene", "Tinted glazing and bright-surface shadow suppression are synthetic-scene heuristics", "Touching/occluded vehicles may still merge and fragment tracks", "Track IDs are local; no multi-camera reidentification", "No learned classification confidence"],
                "dependencies": {"numpy": np.__version__, "opencv": cv2.__version__},
            })
            with (self.output / "frames.csv").open("w", newline="", encoding="utf-8-sig") as stream:
                csv.writer(stream).writerow(["frame", "simulationTime", "detectionCount", "activeTracks", "confirmedTracks", "crossedDown", "crossedUp", "flowLast60SimSeconds", "occupancyPercent", "processingMs"])
            with (self.output / "crossings.csv").open("w", newline="", encoding="utf-8-sig") as stream:
                csv.writer(stream).writerow(["frame", "simulationTime", "trackId", "direction", "lineYNormalized"])
            with (self.output / "tracks.csv").open("w", newline="", encoding="utf-8-sig") as stream:
                csv.writer(stream).writerow(["frame", "simulationTime", "trackId", "x", "y", "width", "height", "centerX", "centerY", "confirmed", "ageSeconds", "stationarySeconds", "crossing"])

    def side_of(self, y):
        return 1 if y > self.line_px + self.hysteresis else (-1 if y < self.line_px - self.hysteresis else 0)

    def detect(self, image):
        difference = cv2.absdiff(image, self.background)
        changed = np.max(difference, axis=2) >= 24
        mask = changed.astype(np.uint8) * 255
        # On bright pavement a cast shadow mostly scales all three channels.
        # Compare chromaticity only where the clean reference is bright enough
        # to distinguish attenuation from a dark body or wheel on asphalt.
        bright_changes = changed & (np.max(self.background, axis=2) >= 128)
        if bright_changes.any():
            pixel = image[bright_changes].astype(np.float32)
            reference = self.background[bright_changes].astype(np.float32)
            attenuation = pixel.sum(axis=1) / reference.sum(axis=1)
            residual = np.max(np.abs(pixel - reference * attenuation[:, None]), axis=1)
            shadow = (attenuation >= 0.38) & (attenuation < 0.94) & (residual < 10)
            mask[bright_changes] = np.where(shadow, 0, 255)
        # Closing connects window/roof patches without a dilation-only box expansion.
        mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, np.ones((3, 3), np.uint8))
        count, labels, stats, _ = cv2.connectedComponentsWithStats(mask, 8, cv2.CV_32S)
        detections, foreground = [], 0
        minimum = max(12, int(self.width * self.height * 0.000025))
        for label in range(1, count):
            x, y, w, h, area = map(int, stats[label])
            if area < minimum or w < 3 or h < 3 or area > self.width * self.height * 0.35:
                continue
            local_mask = labels[y:y + h, x:x + w] == label
            for region in self.separate_touching(local_mask, image[y:y + h, x:x + w]):
                yy, xx = np.where(region)
                area = len(xx)
                if area < minimum:
                    continue
                left, top, rw, rh = int(xx.min()), int(yy.min()), int(xx.max() - xx.min() + 1), int(yy.max() - yy.min() + 1)
                if rw < 3 or rh < 3:
                    continue
                colour = np.mean(image[y:y + h, x:x + w][region], axis=0)
                strength = float(np.mean(np.max(difference[y:y + h, x:x + w], axis=2)[region]) / 255.0)
                detections.append({"x": x + left, "y": y + top, "width": rw, "height": rh, "score": round(strength, 4), "pixelArea": area,
                                   "_center": np.array([x + np.mean(xx), y + np.mean(yy)], float), "_colour": colour})
                foreground += area
        # Deterministic ordering and bounded association work if the scene becomes noisy.
        detections.sort(key=lambda d: (-d["pixelArea"], d["x"], d["y"]))
        if len(detections) > 128:
            detections = detections[:128]
            foreground = sum(d["pixelArea"] for d in detections)
        return detections, foreground

    @staticmethod
    def separate_touching(foreground, image):
        """Split touching synthetic bodies using their separate dark roof regions.

        Otsu intensity separation and connected roof seeds are computed exclusively
        from this RGB crop. Pixel assignment uses image-space roof anchors, slightly
        lowered toward the body; it never accesses an object ID, mask label or 3-D
        position. A single-tone component stays intact. This controlled-scene cue is
        deliberately recorded as a heuristic, not a general real-vehicle classifier.
        """
        brightness = np.max(image, axis=2)
        threshold, _ = cv2.threshold(brightness[foreground], 0, 255, cv2.THRESH_BINARY + cv2.THRESH_OTSU)
        # Neutral tyres and pillars are separate dark components on a single
        # sedan. Use tinted glazing as a roof cue, joining windows separated by
        # a narrow pillar before proposing multiple bodies.
        tinted = np.ptp(image, axis=2) >= 14
        dark = np.uint8(foreground & (brightness <= threshold) & tinted) * 255
        radius = max(1, min(5, round(min(foreground.shape) * 0.09)))
        kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (radius * 2 + 1, radius * 2 + 1))
        dark = cv2.morphologyEx(dark, cv2.MORPH_CLOSE, kernel)
        count, labels, stats, centers = cv2.connectedComponentsWithStats(dark, 8, cv2.CV_32S)
        seeds = [j for j in range(1, count) if stats[j, 4] >= 12 and stats[j, 2] >= 3 and stats[j, 3] >= 3]
        if len(seeds) < 2 or len(seeds) > 12:
            return [foreground]
        yy, xx = np.indices(foreground.shape)
        scores = []
        for seed in seeds:
            cx, cy = centers[seed]
            height = stats[seed, 3]
            distance = (xx - cx) ** 2 + (yy - cy - height * 0.5) ** 2
            distance[labels == seed] = 0
            scores.append(distance)
        nearest = np.argmin(np.stack(scores), axis=0)
        return [foreground & (nearest == k) for k in range(len(seeds))]

    def association(self, detections, timestamp):
        costs = []
        for track in self.tracks:
            dt = max(0.0, timestamp - track.last_time)
            predicted = track.center + track.velocity * min(dt, 3.0)
            diagonal = math.hypot(track.box[2], track.box[3])
            gate = max(26.0, diagonal * 1.8) + min(120.0, np.linalg.norm(track.velocity) * dt * 0.6)
            predicted_box = track.box.copy()
            predicted_box[:2] += predicted - track.center
            row = []
            for detection in detections:
                distance = float(np.linalg.norm(detection["_center"] - predicted))
                box = np.array([detection[k] for k in ("x", "y", "width", "height")], float)
                ratio = max(box[2] * box[3], track.box[2] * track.box[3]) / max(1.0, min(box[2] * box[3], track.box[2] * track.box[3]))
                if distance > gate or ratio > 5:
                    row.append(1000.0)
                else:
                    appearance = float(np.linalg.norm(detection["_colour"] - track.colour)) / 441.673
                    row.append(distance / gate + 0.35 * (1.0 - box_iou(predicted_box, box)) + 0.4 * appearance)
            row += [1.55] * len(self.tracks)
            costs.append(row)
        assignment = hungarian(costs)
        return [(i, j) for i, j in enumerate(assignment) if 0 <= j < len(detections) and costs[i][j] < 1.55]

    def update_tracks(self, detections, timestamp, frame):
        self.tracks = [t for t in self.tracks if timestamp - t.last_time <= 5.0 and t.missed < 12]
        matched = self.association(detections, timestamp)
        used_tracks, used_detections = {i for i, _ in matched}, {j for _, j in matched}
        new_events = []
        for i, j in matched:
            track, detection = self.tracks[i], detections[j]
            center = detection["_center"]
            dt = timestamp - track.last_time
            if dt <= 0:
                continue
            displacement = center - track.center
            instant = displacement / dt
            track.velocity = instant if track.hits < 3 else 0.65 * instant + 0.35 * track.velocity
            threshold = max(2.0, math.hypot(track.box[2], track.box[3]) * 0.005)
            track.stationary_seconds = track.stationary_seconds + dt if np.linalg.norm(instant) <= threshold else 0.0
            track.box = np.array([detection[k] for k in ("x", "y", "width", "height")], float)
            track.center, track.colour = center, 0.8 * detection["_colour"] + 0.2 * track.colour
            track.last_time, track.hits, track.missed = timestamp, track.hits + 1, 0
            track.path.append((float(center[0]), float(center[1])))
            side = self.side_of(center[1])
            if side:
                if track.side and side != track.side and track.hits >= 2 and not track.crossing:
                    track.crossing = "down" if side > 0 else "up"
                    self.counts[track.crossing] += 1
                    event = {"trackId": track.id, "direction": track.crossing, "simulationTime": timestamp, "frame": frame}
                    self.events.append(event)
                    new_events.append(event)
                track.side = side
        for i, track in enumerate(self.tracks):
            if i not in used_tracks:
                track.missed += 1
        for j, detection in enumerate(detections):
            if j in used_detections:
                continue
            box = np.array([detection[k] for k in ("x", "y", "width", "height")], float)
            track = Track(self.next_id, box, detection["_center"], detection["_colour"], timestamp, timestamp)
            track.side = self.side_of(track.center[1])
            track.path.append((float(track.center[0]), float(track.center[1])))
            self.next_id += 1
            self.tracks.append(track)
        while self.events and self.events[0]["simulationTime"] <= timestamp - 60:
            self.events.popleft()
        return new_events

    def process(self, payload):
        start = time.perf_counter()
        if key_of(payload) != self.key:
            raise InputError("Frame identity does not match calibration session")
        frame, timestamp = frame_metadata(payload)
        if frame <= self.frame:
            raise InputError("Frame serial must increase; duplicate/out-of-order input was not processed")
        if timestamp < self.timestamp:
            raise InputError("Simulation time moved backwards; create a new epoch/background")
        width = int(number(payload.get("width", self.width), "width"))
        height = int(number(payload.get("height", self.height), "height"))
        if (width, height) != (self.width, self.height):
            raise InputError("Camera resolution changed; register a new background")
        image, raw = decode_png(payload.get("imageBase64"), width, height)
        detections, foreground = self.detect(image)
        # Identical paused time may be submitted again for display; never accrue
        # confirmation, stationarity or crossing events by repeating a paused frame.
        repeated_time = self.last_result is not None and timestamp == self.timestamp
        time_gap = timestamp - self.timestamp if self.last_result is not None else 0.0
        gap_reset = time_gap > 5.0
        if gap_reset:
            # Do not fabricate trajectories or line passages across an unobserved gap.
            self.tracks.clear()
        events = [] if repeated_time else self.update_tracks(detections, timestamp, frame)
        self.frame, self.timestamp, self.last_active = frame, timestamp, time.monotonic()
        self.processed_frames += 1
        if self.first_frame_time is None:
            self.first_frame_time = timestamp
        visible_tracks = []
        for track in self.tracks:
            if track.missed != 0:
                continue
            visible_tracks.append({"id": track.id, "x": int(track.box[0]), "y": int(track.box[1]),
                "width": int(track.box[2]), "height": int(track.box[3]), "centerX": float(track.center[0]), "centerY": float(track.center[1]),
                "confirmed": track.hits >= 2, "ageSeconds": round(timestamp - track.first_time, 3),
                "stationarySeconds": round(track.stationary_seconds, 3), "hits": track.hits,
                "crossing": track.crossing, "path": [{"x": x, "y": y} for x, y in track.path]})
        elapsed = max(0.0, timestamp - self.first_frame_time)
        result = {"ok": True, "service": SERVICE, "sessionId": self.session_id,
            "runId": self.key[0], "cameraId": self.key[1], "epoch": self.key[2],
            "frame": frame, "simulationTime": timestamp, "width": width, "height": height,
            "algorithm": ALGORITHM, "lineY": self.line_y, "lineX1": 0.0, "lineX2": 1.0,
            "detections": [{k: v for k, v in d.items() if not k.startswith("_")} for d in detections],
            "tracks": visible_tracks, "events": events, "repeatedSimulationTime": repeated_time,
            "trackingResetForGap": gap_reset, "frameGapSimSeconds": time_gap,
            "warning": "Image gap exceeded 5 simulation seconds; track continuity reset, prior counts retained" if gap_reset else "",
            "stats": {"detectionCount": len(detections), "activeTracks": len(visible_tracks),
                "confirmedTracks": sum(t["confirmed"] for t in visible_tracks), "totalTracks": self.next_id - 1,
                "crossedDown": self.counts["down"], "crossedUp": self.counts["up"],
                "crossedTotal": sum(self.counts.values()), "flowLast60SimSeconds": len(self.events),
                "flowWindowSeconds": min(60.0, elapsed), "elapsedSimulationSeconds": elapsed,
                "occupancyPercent": round(100.0 * foreground / (width * height), 4),
                "stoppedTracks": sum(t["confirmed"] and t["stationarySeconds"] >= 3 for t in visible_tracks)},
            "processingMs": round((time.perf_counter() - start) * 1000, 3),
            "outputDirectory": str(self.output.resolve()) if self.output else "",
            "inputSha256": hashlib.sha256(raw).hexdigest(), "backgroundSha256": self.background_sha256}
        if self.output:
            with (self.output / "predictions.jsonl").open("a", encoding="utf-8") as stream:
                stream.write(json.dumps(result, ensure_ascii=False, allow_nan=False) + "\n")
            with (self.output / "frames.csv").open("a", newline="", encoding="utf-8-sig") as stream:
                s = result["stats"]
                csv.writer(stream).writerow([frame, timestamp, s["detectionCount"], s["activeTracks"], s["confirmedTracks"], s["crossedDown"], s["crossedUp"], s["flowLast60SimSeconds"], s["occupancyPercent"], result["processingMs"]])
            if visible_tracks:
                with (self.output / "tracks.csv").open("a", newline="", encoding="utf-8-sig") as stream:
                    csv.writer(stream).writerows([frame, timestamp, t["id"], t["x"], t["y"], t["width"], t["height"], t["centerX"], t["centerY"], t["confirmed"], t["ageSeconds"], t["stationarySeconds"], t["crossing"]] for t in visible_tracks)
            if events:
                with (self.output / "crossings.csv").open("a", newline="", encoding="utf-8-sig") as stream:
                    csv.writer(stream).writerows([e["frame"], e["simulationTime"], e["trackId"], e["direction"], self.line_y] for e in events)
            # One inspectable input/output pair per session, bounded disk growth.
            (self.output / "latest-rgb.png").write_bytes(raw)
            json_write(self.output / "latest-result.json", result)
        self.last_result = result
        return result


class VisionEngine:
    def __init__(self, output_root=None, max_sessions=24):
        self.sessions = OrderedDict()
        self.output_root = Path(output_root) if output_root else None
        self.max_sessions = max_sessions
        self.lock = threading.RLock()

    def background(self, payload):
        with self.lock:
            session = VisionSession(payload, self.output_root)
            self.sessions[session.key] = session
            self.sessions.move_to_end(session.key)
            while len(self.sessions) > self.max_sessions:
                self.sessions.popitem(last=False)
            return {"ok": True, "service": SERVICE, "sessionId": session.session_id,
                "runId": session.key[0], "cameraId": session.key[1], "epoch": session.key[2],
                "width": session.width, "height": session.height, "lineY": session.line_y,
                "outputDirectory": str(session.output.resolve()) if session.output else "",
                "algorithm": ALGORITHM, "backgroundSha256": session.background_sha256}

    def frame(self, payload):
        with self.lock:
            key = key_of(payload)
            if key not in self.sessions:
                raise InputError("No reference for this run/camera/epoch; register /background first")
            session = self.sessions[key]
            result = session.process(payload)
            self.sessions.move_to_end(key)
            return result


class VisionServer(ThreadingHTTPServer):
    daemon_threads = True
    allow_reuse_address = True

    def __init__(self, address, output_root, parent_pid=0):
        super().__init__(address, VisionHandler)
        self.engine = VisionEngine(output_root)
        self.instance_id = uuid.uuid4().hex
        self.parent_pid = parent_pid
        self.closed = threading.Event()

    def health(self):
        return {"ok": True, "service": SERVICE, "version": VERSION, "pid": os.getpid(),
            "instanceId": self.instance_id, "parentPid": self.parent_pid,
            "algorithm": ALGORITHM, "opencv": cv2.__version__, "numpy": np.__version__,
            "sessionCount": len(self.engine.sessions), "inferenceSource": "RGB only; static reference; no SUMO/instance-mask input"}


class VisionHandler(BaseHTTPRequestHandler):
    server_version = SERVICE + "/" + VERSION

    def log_message(self, fmt, *args):
        LOG.debug(fmt, *args)

    def local_request(self):
        origin = self.headers.get("Origin")
        if origin:
            try:
                parsed = urlparse(origin)
                allowed = parsed.scheme == "http" and parsed.hostname in ("127.0.0.1", "localhost") and parsed.port == self.server.server_port
            except ValueError:
                allowed = False
            if not allowed:
                return False
        host = self.headers.get("Host", "")
        return host in (f"127.0.0.1:{self.server.server_port}", f"localhost:{self.server.server_port}")

    def respond(self, status, value):
        raw = json.dumps(value, ensure_ascii=False, allow_nan=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(raw)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        try:
            self.wfile.write(raw)
        except (BrokenPipeError, ConnectionResetError):
            pass

    def do_GET(self):
        if not self.local_request():
            self.respond(403, {"ok": False, "error": "Local same-origin requests only"})
        elif self.path == "/health":
            self.respond(200, self.server.health())
        else:
            self.respond(404, {"ok": False, "error": "Unknown endpoint"})

    def do_POST(self):
        if not self.local_request():
            self.respond(403, {"ok": False, "error": "Local same-origin requests only"})
            return
        try:
            if self.headers.get_content_type() != "application/json":
                raise InputError("application/json required")
            length = int(self.headers.get("Content-Length", "0"))
            if length < 2 or length > MAX_BODY:
                raise InputError("Request body size invalid")
            self.connection.settimeout(15)
            payload = json.loads(self.rfile.read(length))
            if not isinstance(payload, dict):
                raise InputError("JSON object required")
            if self.path == "/background":
                result = self.server.engine.background(payload)
            elif self.path == "/frame":
                result = self.server.engine.frame(payload)
            elif self.path == "/shutdown":
                if payload.get("instanceId") != self.server.instance_id:
                    self.respond(409, {"ok": False, "error": "Service instance does not match owner"})
                    return
                result = {"ok": True, "service": SERVICE, "stopping": True}
                threading.Thread(target=self.server.shutdown, daemon=True).start()
            else:
                self.respond(404, {"ok": False, "error": "Unknown endpoint"})
                return
            self.respond(200, result)
        except (InputError, ValueError, TypeError, KeyError) as error:
            self.respond(400, {"ok": False, "error": str(error)})
        except Exception:
            LOG.exception("Frame request failed")
            self.respond(500, {"ok": False, "error": "Perception processing failed; see local service log"})


def watch_parent(server, parent_pid):
    if os.name == "nt":
        import ctypes
        from ctypes import wintypes
        kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel.OpenProcess.argtypes = (wintypes.DWORD, wintypes.BOOL, wintypes.DWORD)
        kernel.OpenProcess.restype = wintypes.HANDLE
        kernel.WaitForSingleObject.argtypes = (wintypes.HANDLE, wintypes.DWORD)
        kernel.WaitForSingleObject.restype = wintypes.DWORD
        kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
        handle = kernel.OpenProcess(0x00100000, False, parent_pid)
        if not handle:
            server.shutdown()
            return
        try:
            while not server.closed.is_set():
                if kernel.WaitForSingleObject(handle, 500) == 0:
                    LOG.info("Owner exited; stopping this perception service")
                    server.shutdown()
                    return
        finally:
            kernel.CloseHandle(handle)
    else:
        while not server.closed.wait(0.5):
            try:
                os.kill(parent_pid, 0)
            except ProcessLookupError:
                server.shutdown()
                return


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=8766)
    parser.add_argument("--workspace", type=Path, default=Path(__file__).resolve().parent)
    parser.add_argument("--parent-pid", type=int, default=0)
    args = parser.parse_args()
    workspace = args.workspace.resolve()
    (workspace / "logs").mkdir(parents=True, exist_ok=True)
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s", handlers=[
        logging.FileHandler(workspace / "logs" / "perception.log", encoding="utf-8"), logging.StreamHandler()])
    cv2.setNumThreads(2)
    server = VisionServer(("127.0.0.1", args.port), workspace / "runs" / "perception", args.parent_pid)
    if args.parent_pid:
        threading.Thread(target=watch_parent, args=(server, args.parent_pid), daemon=True).start()
    def shutdown(signum, frame):
        threading.Thread(target=server.shutdown, daemon=True).start()
    signal.signal(signal.SIGINT, shutdown)
    if hasattr(signal, "SIGTERM"):
        signal.signal(signal.SIGTERM, shutdown)
    LOG.info("%s %s on 127.0.0.1:%s; RGB-only foreground baseline; pid=%s", SERVICE, VERSION, args.port, os.getpid())
    try:
        server.serve_forever(poll_interval=0.2)
    finally:
        server.closed.set()
        server.server_close()
        LOG.info("Perception service stopped")


if __name__ == "__main__":
    main()
