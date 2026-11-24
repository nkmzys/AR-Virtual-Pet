"""Receive experiment events from a Unity app; Python standard library only."""
import argparse
import csv
import datetime as dt
import json
import os
from pathlib import Path
import re
import socket
import sqlite3
import time

FIELDS = ["timestamp", "event", "event_id", "session_id", "device_id", "condition", "sequence", "pc_received_at", "duration_seconds"]
ID = re.compile(r"^[0-9a-f]{32}$")
EVENT = re.compile(r"^[a-z][a-z0-9_]{0,63}$")


def validate(record):
    if not isinstance(record, dict) or record.get("version") != 1:
        raise ValueError("Unsupported log record")
    for field in ("event_id", "session_id", "device_id"):
        if not isinstance(record.get(field), str) or not ID.fullmatch(record[field]):
            raise ValueError("Invalid " + field)
    if not isinstance(record.get("event"), str) or not EVENT.fullmatch(record["event"]):
        raise ValueError("Invalid event name")
    if not isinstance(record.get("condition"), str) or not 1 <= len(record["condition"]) <= 128:
        raise ValueError("Invalid condition")
    if not isinstance(record.get("timestamp"), str) or not 1 <= len(record["timestamp"]) <= 64:
        raise ValueError("Invalid timestamp")
    stamp = dt.datetime.fromisoformat(record["timestamp"])
    if stamp.utcoffset() is None:
        raise ValueError("Timestamp requires timezone")
    if type(record.get("sequence")) is not int or not 1 <= record["sequence"] <= 2**63 - 1:
        raise ValueError("Invalid sequence")
    return record


class LogStore:
    def __init__(self, directory):
        self.directory = Path(directory).resolve()
        self.directory.mkdir(parents=True, exist_ok=True)
        self.database = sqlite3.connect(self.directory / "events.sqlite3")
        self.database.execute("PRAGMA synchronous=FULL")
        self.database.execute("CREATE TABLE IF NOT EXISTS events (event_id TEXT PRIMARY KEY, session_id TEXT NOT NULL, payload TEXT NOT NULL, pc_received_at TEXT NOT NULL)")
        self.database.commit()
        # Regenerate CSVs from the durable ledger after an interrupted export.
        for (session,) in self.database.execute("SELECT DISTINCT session_id FROM events").fetchall():
            self.export(session)

    def close(self):
        self.database.close()

    def save(self, record):
        validate(record)
        payload = json.dumps(record, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
        existing = self.database.execute("SELECT payload FROM events WHERE event_id=?", (record["event_id"],)).fetchone()
        if existing and existing[0] != payload:
            raise ValueError("Conflicting payload for existing event ID")
        fresh = existing is None
        if fresh:
            with self.database:
                self.database.execute("INSERT INTO events VALUES(?,?,?,?)", (record["event_id"], record["session_id"], payload, dt.datetime.now().astimezone().isoformat()))
        # Export must succeed before ACK, including when the event was already committed.
        path = self.export(record["session_id"])
        return fresh, path

    def export(self, session):
        rows = self.database.execute("SELECT payload,pc_received_at FROM events WHERE session_id=? ORDER BY rowid", (session,)).fetchall()
        if not rows:
            return None
        first = json.loads(rows[0][0])
        label = re.sub(r"[^A-Za-z0-9_-]", "_", first["condition"])[:80]
        path = self.directory / (label + "_" + session + ".csv")
        temporary = path.with_suffix(".csv.tmp")
        accepted = None
        with temporary.open("w", encoding="utf-8-sig", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=FIELDS)
            writer.writeheader()
            for payload, received in rows:
                record = json.loads(payload)
                duration = ""
                if record["event"] == "accepted":
                    accepted = dt.datetime.fromisoformat(record["timestamp"])
                elif record["event"] == "exercise_completed" and accepted is not None:
                    duration = format((dt.datetime.fromisoformat(record["timestamp"]) - accepted).total_seconds(), ".3f")
                elif record["event"] == "waiting_returned":
                    accepted = None
                writer.writerow({**{field: record[field] for field in FIELDS[:7]}, "pc_received_at": received, "duration_seconds": duration})
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(temporary, path)
        return path


def receive_connection(connection, store):
    connection.settimeout(10)
    with connection.makefile("rb") as reader:
        while True:
            line = reader.readline(8193)
            if not line:
                raise ConnectionError("App disconnected")
            if len(line) > 8192 or not line.endswith(b"\n"):
                raise ValueError("Log line too long or incomplete")
            if line == b"PING\n":
                connection.sendall(b"PONG\n")
                continue
            record = validate(json.loads(line.decode("utf-8")))
            fresh, path = store.save(record)
            connection.sendall(("ACK " + record["event_id"] + "\n").encode("ascii"))
            if fresh:
                print(record["timestamp"] + "  " + record["condition"] + "  " + record["event"], flush=True)
                print("CSV: " + str(path), flush=True)
                if record["event"] == "exercise_completed":
                    # The same duration is stored in the CSV duration_seconds column.
                    prior = store.database.execute("SELECT payload FROM events WHERE session_id=? ORDER BY rowid", (record["session_id"],)).fetchall()
                    accepted = [json.loads(row[0]) for row in prior if json.loads(row[0])["event"] == "accepted"]
                    if accepted:
                        elapsed = (dt.datetime.fromisoformat(record["timestamp"]) - dt.datetime.fromisoformat(accepted[-1]["timestamp"])).total_seconds()
                        print("Exercise duration: {:.3f} seconds".format(elapsed), flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--target-address", required=True, help="Current Beam Pro IP, or 127.0.0.1 for Editor")
    parser.add_argument("--port", type=int, default=5056)
    parser.add_argument("--output-directory", type=Path, default=Path(__file__).resolve().parents[2] / "Logs" / "Experiment1PC")
    args = parser.parse_args()
    if not 1024 <= args.port <= 65535:
        parser.error("port must be between 1024 and 65535")
    store = LogStore(args.output_directory)
    print("PC log folder: " + str(store.directory), flush=True)
    print("Connect to app: {}:{}; Ctrl+C to stop".format(args.target_address, args.port), flush=True)
    try:
        while True:
            try:
                with socket.create_connection((args.target_address, args.port), timeout=5) as connection:
                    print("Connected; receiving retained and live events", flush=True)
                    receive_connection(connection, store)
            except (OSError, ValueError, ConnectionError, sqlite3.Error) as error:
                print("Waiting/retrying: " + str(error), flush=True)
                time.sleep(1)
    except KeyboardInterrupt:
        print("Stopped. Saved CSVs remain in " + str(store.directory), flush=True)
    finally:
        store.close()


if __name__ == "__main__":
    main()
