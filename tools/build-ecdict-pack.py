#!/usr/bin/env python3
import argparse
import csv
import hashlib
import json
import os
import re
import shutil
import sqlite3
import sys
import tempfile
import zipfile
from pathlib import Path


FORM_SEPARATOR = re.compile(r"[/,;]")
FORM_PATTERN = re.compile(r"^[^:]+:(.+)$")


def sha256_file(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        while True:
            chunk = stream.read(1024 * 1024)
            if not chunk:
                break
            digest.update(chunk)
    return digest.hexdigest()


def parse_forms(word, exchange):
    forms = {word.casefold()}
    if exchange:
        for segment in FORM_SEPARATOR.split(exchange):
            segment = segment.strip()
            if not segment:
                continue
            match = FORM_PATTERN.match(segment)
            value = match.group(1).strip() if match else segment
            for form in re.split(r"\s+", value):
                form = form.strip("()[]{}.,!?")
                if form and len(form) <= 100:
                    forms.add(form.casefold())
    return forms


def create_database(csv_path, database_path):
    connection = sqlite3.connect(str(database_path))
    try:
        connection.execute("PRAGMA journal_mode=OFF")
        connection.execute("PRAGMA synchronous=OFF")
        connection.execute("PRAGMA temp_store=MEMORY")
        connection.execute("PRAGMA cache_size=-200000")
        connection.executescript(
            """
            CREATE TABLE entries (
                id INTEGER PRIMARY KEY,
                word TEXT NOT NULL,
                word_lower TEXT NOT NULL,
                phonetic TEXT,
                translation TEXT,
                definition TEXT,
                pos TEXT,
                exchange TEXT,
                bnc INTEGER,
                frq INTEGER
            );
            CREATE TABLE forms (
                form_lower TEXT NOT NULL,
                entry_id INTEGER NOT NULL
            );
            CREATE TABLE metadata (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """
        )

        entry_rows = []
        form_rows = []
        entry_id = 0
        with csv_path.open("r", encoding="utf-8-sig", newline="") as source:
            reader = csv.DictReader(source)
            required = {"word", "phonetic", "translation", "definition", "pos", "exchange"}
            missing = required.difference(reader.fieldnames or [])
            if missing:
                raise ValueError("ECDICT CSV missing columns: " + ", ".join(sorted(missing)))

            for row in reader:
                word = (row.get("word") or "").strip()
                if not word:
                    continue
                entry_id += 1
                entry_rows.append(
                    (
                        entry_id,
                        word,
                        word.casefold(),
                        (row.get("phonetic") or "").strip(),
                        (row.get("translation") or "").strip(),
                        (row.get("definition") or "").strip(),
                        (row.get("pos") or "").strip(),
                        (row.get("exchange") or "").strip(),
                        int(row.get("bnc") or 0),
                        int(row.get("frq") or 0),
                    )
                )
                for form in parse_forms(word, row.get("exchange")):
                    form_rows.append((form, entry_id))

                if len(entry_rows) >= 5000:
                    connection.executemany(
                        "INSERT INTO entries VALUES (?,?,?,?,?,?,?,?,?,?)",
                        entry_rows,
                    )
                    connection.executemany(
                        "INSERT INTO forms VALUES (?,?)",
                        form_rows,
                    )
                    entry_rows.clear()
                    form_rows.clear()

        if entry_rows:
            connection.executemany(
                "INSERT INTO entries VALUES (?,?,?,?,?,?,?,?,?,?)",
                entry_rows,
            )
            connection.executemany("INSERT INTO forms VALUES (?,?)", form_rows)

        connection.execute(
            "CREATE UNIQUE INDEX idx_entries_word_lower ON entries(word_lower)"
        )
        connection.execute("CREATE INDEX idx_forms_form_lower ON forms(form_lower)")
        connection.execute(
            "INSERT INTO metadata VALUES (?,?)",
            ("source", "ECDICT"),
        )
        connection.execute(
            "INSERT INTO metadata VALUES (?,?)",
            ("license", "MIT"),
        )
        connection.commit()
        connection.execute("VACUUM")
        connection.commit()
    finally:
        connection.close()


def build_pack(args):
    csv_path = Path(args.csv).resolve()
    license_path = Path(args.license).resolve()
    output_path = Path(args.output).resolve()
    output_path.parent.mkdir(parents=True, exist_ok=True)

    if not csv_path.exists():
        raise FileNotFoundError(csv_path)
    if not license_path.exists():
        raise FileNotFoundError(license_path)

    with tempfile.TemporaryDirectory(prefix="YiDaZiEcdictPack-") as temp_name:
        pack_dir = Path(temp_name)
        database_path = pack_dir / "dictionary.sqlite"
        print("Building SQLite dictionary index...", flush=True)
        create_database(csv_path, database_path)

        database_hash = sha256_file(database_path)
        database_size = database_path.stat().st_size
        manifest = {
            "schemaVersion": 1,
            "id": "ecdict-en-zh",
            "name": "ECDICT 英汉离线词典",
            "type": "dictionary",
            "version": args.version,
            "sourceLanguage": "en",
            "targetLanguage": "zh-Hans",
            "databaseFile": "dictionary.sqlite",
            "sha256": database_hash,
            "sizeBytes": database_size,
            "license": "MIT",
            "attribution": "ECDICT by skywind3000 and contributors, MIT License",
            "homepage": "https://github.com/skywind3000/ECDICT",
        }
        (pack_dir / "manifest.json").write_text(
            json.dumps(manifest, ensure_ascii=False, indent=2),
            encoding="utf-8",
        )
        shutil.copyfile(license_path, pack_dir / "LICENSE-ECDICT.txt")
        (pack_dir / "SOURCE.txt").write_text(
            "Source: https://github.com/skywind3000/ECDICT\n"
            "License: MIT\n"
            "This pack is an offline lookup index, not a sentence translation model.\n",
            encoding="utf-8",
        )

        if output_path.exists():
            output_path.unlink()
        print("Compressing offline pack...", flush=True)
        with zipfile.ZipFile(
            output_path,
            "w",
            compression=zipfile.ZIP_DEFLATED,
            compresslevel=9,
        ) as archive:
            for file in sorted(pack_dir.iterdir()):
                archive.write(file, file.name)

    print(
        json.dumps(
            {
                "output": str(output_path),
                "databaseBytes": database_size,
                "databaseSha256": database_hash,
                "zipBytes": output_path.stat().st_size,
            },
            ensure_ascii=False,
        )
    )


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--csv", required=True)
    parser.add_argument("--license", required=True)
    parser.add_argument("--output", required=True)
    parser.add_argument("--version", default="2026.10.31")
    build_pack(parser.parse_args())


if __name__ == "__main__":
    main()
