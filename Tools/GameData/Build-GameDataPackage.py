"""构建包含 Retail / Forever 的离线技能、物品目录（仅使用 Python 标准库）。"""
import argparse
import concurrent.futures
import csv
import hashlib
import http.client
import io
import json
import os
from pathlib import Path
import re
import struct
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
import zipfile
from datetime import datetime, timezone

_path_locks = {}
_path_locks_guard = threading.Lock()
_connections = threading.local()
_tooltip_semaphore = threading.Semaphore(8)
_offline = False

_DEFAULT_RETAIL_BUILD = "12.1.7.71423"
_DEFAULT_FOREVER_BUILD = "1.60.1.71346"
_LISTFILE_URL = "https://github.com/wowdev/wow-listfile/releases/latest/download/community-listfile.csv"
_WAGO_BUILDS_URL = "https://wago.tools/api/builds"
_PERSISTENT_HOSTS = {"wow.zamimg.com", "nether.wowhead.com"}


class _NotFoundError(RuntimeError):
    """远端明确返回 404，不需要重复退避重试。"""


def _open_https_connection(hostname, timeout):
    proxy = urllib.request.getproxies().get("https") or urllib.request.getproxies().get("http")
    if proxy:
        parsed_proxy = urllib.parse.urlsplit(proxy if "://" in proxy else "http://" + proxy)
        if parsed_proxy.scheme in ("http", "https") and parsed_proxy.hostname and not parsed_proxy.username:
            port = parsed_proxy.port or (443 if parsed_proxy.scheme == "https" else 80)
            connection = http.client.HTTPSConnection(parsed_proxy.hostname, port, timeout=timeout)
            connection.set_tunnel(hostname, 443)
            return connection
        return None
    return http.client.HTTPSConnection(hostname, timeout=timeout)


def read_url(url, timeout=60):
    # 图标 CDN 与 Wowhead tooltip 支持持久连接（含 HTTP 代理隧道），避免数万次重复 TLS 握手。
    parsed = urllib.parse.urlsplit(url)
    if parsed.scheme == "https" and parsed.hostname in _PERSISTENT_HOSTS:
        attr = "conn_" + parsed.hostname.replace(".", "_")
        target = parsed.path + (f"?{parsed.query}" if parsed.query else "")
        for reuse_attempt in range(2):
            connection = getattr(_connections, attr, None)
            reused = connection is not None
            if connection is None:
                connection = _open_https_connection(parsed.hostname, timeout)
                if connection is None:
                    break
                setattr(_connections, attr, connection)
            try:
                connection.request("GET", target, headers={"User-Agent": "Shigure-DataBuilder/2.0", "Connection": "keep-alive"})
                response = connection.getresponse()
                data = response.read()
                if response.status == 404:
                    raise _NotFoundError(f"HTTP 404: {url}")
                if response.status != 200:
                    raise ValueError(f"HTTP {response.status}: {url}")
                return data
            except _NotFoundError:
                raise
            except Exception:
                try:
                    connection.close()
                except Exception:
                    pass
                setattr(_connections, attr, None)
                if reused and reuse_attempt == 0:
                    continue
                raise
    request = urllib.request.Request(url, headers={"User-Agent": "Shigure-DataBuilder/2.0"})
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            return response.read()
    except urllib.error.HTTPError as error:
        if error.code == 404:
            raise _NotFoundError(f"HTTP 404: {url}") from error
        raise


def sha(data):
    return hashlib.sha256(data).hexdigest()


def file_sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def fetch(url, path, validate=None, timeout=60, cache_not_found=None):
    # 不同 FileDataID 可能引用同一图标名；同一个缓存文件只允许一个下载事务。
    with _path_locks_guard:
        lock = _path_locks.setdefault(path, threading.Lock())
    with lock:
        return fetch_locked(url, path, validate, timeout=timeout, cache_not_found=cache_not_found)


def fetch_locked(url, path, validate=None, timeout=60, cache_not_found=None):
    if path.exists():
        data = path.read_bytes()
        if validate is None or validate(data):
            return data
    if _offline:
        raise FileNotFoundError("离线缓存未命中: " + url)
    failure = None
    for attempt in range(3):
        try:
            data = read_url(url, timeout=timeout)
            if validate and not validate(data):
                raise ValueError("响应格式不正确: " + url)
            path.parent.mkdir(parents=True, exist_ok=True)
            temporary = path.with_suffix(path.suffix + ".download")
            temporary.write_bytes(data)
            temporary.replace(path)
            return data
        except _NotFoundError as error:
            if cache_not_found is not None:
                path.parent.mkdir(parents=True, exist_ok=True)
                temporary = path.with_suffix(path.suffix + ".download")
                temporary.write_bytes(cache_not_found)
                temporary.replace(path)
                return cache_not_found
            raise error
        except Exception as error:
            failure = error
            time.sleep(attempt + 1)
    raise RuntimeError(str(failure))


def resolve_build(value, product, pattern, label):
    if value == "latest":
        if _offline:
            raise ValueError(f"离线模式不能使用 --{label.lower()}-build latest，请提供具体构建号")
        builds = json.loads(read_url(_WAGO_BUILDS_URL, timeout=30).decode("utf-8"))
        entries = builds.get(product)
        if not entries:
            raise ValueError(f"wago.tools 未返回 {product} 的构建列表")
        value = entries[0]["version"]
        print(f"解析最新 {label} 构建号 ({product}): {value}", flush=True)
    if not re.fullmatch(pattern, value):
        raise ValueError(f"{label} 构建号格式无效: {value}")
    return value


def import_retail(path):
    """原样保留旧包的 ID / 名称 / 图标关系，不推断旧包来源或构建号。"""
    stream = path.open("rb")
    header = stream.read(56)
    magic, version, spell_count, icon_count, name_count, spell_offset, icon_offset, name_offset, data_offset = struct.unpack("<8siiiiqqqq", header)
    if magic != b"SHGICN1\0" or version != 1:
        stream.close()
        raise ValueError("Retail 输入必须是现有 v1 数据包；请保留原包用于重复构建")

    def maps(offset, count):
        stream.seek(offset)
        return dict(struct.unpack("<qi", stream.read(12)) for _ in range(count))

    def names(offset, count):
        stream.seek(offset)
        result = {}
        for _ in range(count):
            entry_id, length = struct.unpack("<qi", stream.read(12))
            result.setdefault(entry_id, stream.read(length).decode("utf-8"))
        return result

    spell_map = maps(spell_offset, spell_count)
    spell_names = names(name_offset, name_count)
    stream.seek(icon_offset)
    locations = [struct.unpack("<qi", stream.read(12)) for _ in range(icon_count)]
    stream.seek(-48, 2)
    footer = stream.read(48)
    item_map, item_names = {}, {}
    if footer[:8] == b"SHGITM1\0":
        _, item_count, item_name_count, item_offset, item_name_offset, _, _ = struct.unpack("<8siiqqqq", footer)
        item_map = maps(item_offset, item_count)
        item_names = names(item_name_offset, item_name_count)
    digest = file_sha(path)
    info = {"version": "Retail", "build": None, "locale": "imported", "sources": [{"kind": "legacy-package", "sha256": digest}]}
    return stream, locations, spell_map, spell_names, item_map, item_names, info


def load_listfile(cache):
    list_path = cache / "community-listfile.csv"
    if not list_path.exists():
        if _offline:
            raise FileNotFoundError("离线缓存未命中: " + _LISTFILE_URL)
        list_path.parent.mkdir(parents=True, exist_ok=True)
        temporary = list_path.with_suffix(".csv.download")
        request = urllib.request.Request(_LISTFILE_URL, headers={"User-Agent": "Shigure-DataBuilder/2.0"})
        with urllib.request.urlopen(request, timeout=120) as response, temporary.open("wb") as out:
            while True:
                chunk = response.read(1024 * 512)
                if not chunk:
                    break
                out.write(chunk)
        temporary.replace(list_path)
    digest = file_sha(list_path)
    icons = {}
    with list_path.open("r", encoding="utf-8-sig", errors="replace") as stream:
        for line in stream:
            number, sep, filename = line.partition(";")
            if sep and number.isdigit() and filename.lower().startswith("interface/icons/"):
                icons[int(number)] = Path(filename.strip()).stem.lower()
    print(f"加载 community-listfile.csv 图标映射: {len(icons):,}", flush=True)
    return icons, {"url": _LISTFILE_URL, "sha256": digest}


def is_valid_jpeg(data):
    return 512 <= len(data) <= 10 * 1024 * 1024 and data.startswith(b"\xff\xd8") and data.endswith(b"\xff\xd9")


def build_version_catalog(version, build_id, data_env, cache, listfile_icons, listfile_source, workers):
    source_dir = cache / build_id
    sources = []

    def table(name, locale):
        url = f"https://wago.tools/db2/{name}/csv?build={build_id}&locale={locale}"
        data = fetch(url, source_dir / f"{name}-{locale}.csv", lambda b: b.lstrip(b"\xef\xbb\xbf").startswith(b"ID,"), timeout=120)
        rows = list(csv.DictReader(io.StringIO(data.decode("utf-8-sig"))))
        if not rows or len({int(r["ID"]) for r in rows}) != len(rows):
            raise ValueError(f"{version} 源表为空或 ID 重复: {name}")
        sources.append({"url": url, "sha256": sha(data), "rows": len(rows)})
        print(f"[{version}] 源表 {name} / {locale}: {len(rows):,}", flush=True)
        return rows

    # 每张表固定同一个构建，中文和英文也不跨构建借用记录。
    spell_zh = table("SpellName", "zhCN")
    spell_en = {int(r["ID"]): r["Name_lang"] for r in table("SpellName", "enUS")}
    misc = table("SpellMisc", "enUS")
    item_zh = table("ItemSparse", "zhCN")
    item_en = {int(r["ID"]): r["Display_lang"] for r in table("ItemSparse", "enUS")}
    items = table("Item", "enUS")
    item_mod_app = table("ItemModifiedAppearance", "enUS")
    item_app = table("ItemAppearance", "enUS")
    manifest_data = table("ManifestInterfaceData", "enUS")
    sources.append(listfile_source)

    spell_icons = {}
    for row in sorted(misc, key=lambda r: (int(r["DifficultyID"]), int(r["ID"]))):
        file_id = int(row["SpellIconFileDataID"])
        if file_id > 0:
            spell_icons.setdefault(int(row["SpellID"]), file_id)

    item_icons = {int(r["ID"]): int(r["IconFileDataID"]) for r in items if int(r["IconFileDataID"]) > 0}
    appearance_icons = {int(r["ID"]): int(r["DefaultIconFileDataID"]) for r in item_app if int(r["DefaultIconFileDataID"]) > 0}
    for row in sorted(item_mod_app, key=lambda r: (int(r["ItemAppearanceModifierID"]), int(r["OrderIndex"]), int(r["ID"]))):
        item_id = int(row["ItemID"])
        if item_id not in item_icons:
            icon_id = appearance_icons.get(int(row["ItemAppearanceID"]))
            if icon_id:
                item_icons[item_id] = icon_id

    spells = []
    for row in spell_zh:
        entry_id = int(row["ID"])
        if entry_id <= 0:
            continue
        name = (row["Name_lang"].strip() or spell_en.get(entry_id, "").strip() or f"技能 {entry_id}")[:4096]
        spells.append({"id": entry_id, "name": name, "fileId": spell_icons.get(entry_id, 0)})
    spells.sort(key=lambda r: r["id"])

    item_records = []
    for row in item_zh:
        entry_id = int(row["ID"])
        if entry_id <= 0:
            continue
        name = (row["Display_lang"].strip() or item_en.get(entry_id, "").strip() or f"物品 {entry_id}")[:4096]
        item_records.append({"id": entry_id, "name": name, "fileId": item_icons.get(entry_id, 0)})
    item_records.sort(key=lambda r: r["id"])

    manifest_icons = {}
    for row in manifest_data:
        file_path = row["FilePath"].replace("\\", "/").lower().strip("/")
        if file_path == "interface/icons" or file_path.startswith("interface/icons/"):
            manifest_icons[int(row["ID"])] = Path(row["FileName"]).stem.lower()

    groups = {}
    for kind, records in (("spell", spells), ("item", item_records)):
        for record in records:
            key = ("file", record["fileId"]) if record["fileId"] else (kind, record["id"])
            groups.setdefault(key, (kind, record["id"], record["fileId"]))

    icon_cache_dir = cache / "icons"
    missing_slugs = set()
    missing_slugs_guard = threading.Lock()
    icon_hash_cache = {}
    icon_hash_guard = threading.Lock()

    def load_icon(slug):
        slug = (slug or "").strip().lower()
        if not re.fullmatch(r"[a-z0-9_.& -]+", slug):
            raise ValueError("未提供有效的图标名")
        with missing_slugs_guard:
            if slug in missing_slugs:
                raise _NotFoundError(f"图标 CDN 404 (cached): {slug}")
        with icon_hash_guard:
            cached = icon_hash_cache.get(slug)
            if cached is not None:
                return cached
        url = "https://wow.zamimg.com/images/wow/icons/large/" + urllib.parse.quote(slug, safe="") + ".jpg"
        path = icon_cache_dir / (slug + ".jpg")
        try:
            data = fetch(url, path, is_valid_jpeg, timeout=40)
        except _NotFoundError:
            with missing_slugs_guard:
                missing_slugs.add(slug)
            raise
        result = (path, sha(data))
        with icon_hash_guard:
            icon_hash_cache[slug] = result
        return result

    def icon_job(pair):
        key, (kind, entry_id, file_id) = pair
        mapping_failures = []
        candidates = []
        if file_id:
            for candidate in (manifest_icons.get(file_id), listfile_icons.get(file_id), str(file_id)):
                if candidate and candidate not in candidates:
                    candidates.append(candidate)
        for slug in candidates:
            try:
                path, digest = load_icon(slug)
                return key, path, digest, None
            except Exception as error:
                mapping_failures.append(f"{slug}: {error}")
        try:
            # 缺少客户端映射或 CDN 别名失效时，以对应版本的 Wowhead tooltip 补充，不跨版本猜测。
            tip_url = f"https://nether.wowhead.com/tooltip/{kind}/{entry_id}?dataEnv={data_env}&locale=4"
            tip_path = source_dir / "tooltips" / f"{kind}-{entry_id}.json"
            if tip_path.exists():
                tip_bytes = tip_path.read_bytes()
            else:
                with _tooltip_semaphore:
                    tip_bytes = fetch(tip_url, tip_path, lambda b: b.startswith(b"{"), timeout=40, cache_not_found=b'{"_status":404}')
            tip = json.loads(tip_bytes)
            if tip.get("_status") == 404:
                raise _NotFoundError(f"Wowhead tooltip 404: {kind}/{entry_id}")
            path, digest = load_icon(tip.get("icon"))
            return key, path, digest, None
        except Exception as error:
            prefix = "；".join(mapping_failures)
            return key, None, None, (prefix + "；" if prefix else "") + str(error)

    failures = {}
    downloaded = {}
    print(f"[{version}] 获取 {len(groups):,} 个独立图标请求（技能 {len(spells):,}，物品 {len(item_records):,}），使用 {workers} 个线程", flush=True)
    started = time.time()
    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        for count, (key, path, digest, failure) in enumerate(pool.map(icon_job, groups.items()), 1):
            if failure:
                failures[str(key)] = failure
            else:
                downloaded[key] = (path, digest)
            if count % 1000 == 0 or count == len(groups):
                elapsed = time.time() - started
                print(f"[{version}] 图标 {count:,}/{len(groups):,}，已获取 {len(downloaded):,}，缺失 {len(failures):,}（{elapsed:.1f}s）", flush=True)

    for kind, records in (("spell", spells), ("item", item_records)):
        for record in records:
            file_id = record.pop("fileId")
            key = ("file", file_id) if file_id else (kind, record["id"])
            record["icon"] = downloaded.get(key, (None, None))[1]

    info = {"version": version, "build": build_id, "locale": "zhCN/enUS", "sources": sources}
    stats = {
        "missingIcons": failures,
        "missingSpellIconIds": [r["id"] for r in spells if not r["icon"]],
        "missingItemIconIds": [r["id"] for r in item_records if not r["icon"]],
        "coverage": {"SpellName": len(spells), "ItemSparse": len(item_records)},
    }
    return info, spells, item_records, downloaded, stats


def build(args):
    global _offline
    _offline = args.offline
    cache = args.cache.resolve()
    forever_build = resolve_build(args.forever_build, "wowf", r"1\.60\.\d+\.\d+", "Forever")
    retail_build = None if args.retail_package else resolve_build(args.retail_build, "wow", r"\d+\.\d+\.\d+\.\d+", "Retail")

    listfile_icons, listfile_source = load_listfile(cache)

    forever_info, forever_spells, forever_items, forever_downloaded, forever_stats = build_version_catalog(
        "Forever", forever_build, 16, cache, listfile_icons, listfile_source, args.workers
    )

    legacy_stream = None
    retail_downloaded = {}
    retail_stats = None
    if args.retail_package:
        legacy_stream, locations, retail_spells_map, retail_spell_names, retail_items_map, retail_item_names, retail_info = import_retail(args.retail_package)
    else:
        retail_info, retail_spells, retail_items, retail_downloaded, retail_stats = build_version_catalog(
            "Retail", retail_build, 1, cache, listfile_icons, listfile_source, args.workers
        )

    args.output.parent.mkdir(parents=True, exist_ok=True)
    temporary = args.output.with_suffix(".shgpack.download")
    seen = set()
    try:
        with zipfile.ZipFile(temporary, "w", compression=zipfile.ZIP_STORED, allowZip64=True) as archive:
            if legacy_stream is not None:
                retail_icons = []
                for offset, length in locations:
                    legacy_stream.seek(offset)
                    data = legacy_stream.read(length)
                    if len(data) != length:
                        raise ValueError("Retail 图标截断")
                    digest = sha(data)
                    retail_icons.append(digest)
                    if digest not in seen:
                        archive.writestr(f"icons/{digest}.jpg", data)
                        seen.add(digest)
                retail_spells = [{"id": entry_id, "name": retail_spell_names.get(entry_id, ""), "icon": retail_icons[index]} for entry_id, index in sorted(retail_spells_map.items())]
                retail_items = [{"id": entry_id, "name": retail_item_names.get(entry_id, ""), "icon": retail_icons[index]} for entry_id, index in sorted(retail_items_map.items())]
            else:
                for path, digest in retail_downloaded.values():
                    if digest not in seen:
                        archive.write(path, f"icons/{digest}.jpg")
                        seen.add(digest)

            for path, digest in forever_downloaded.values():
                if digest not in seen:
                    archive.write(path, f"icons/{digest}.jpg")
                    seen.add(digest)

            catalogs = []
            for info, spell_records, item_rows in (
                (retail_info, retail_spells, retail_items),
                (forever_info, forever_spells, forever_items),
            ):
                version = info["version"]
                info.update({
                    "spellCount": len(spell_records),
                    "itemCount": len(item_rows),
                    "spells": f"catalogs/{version}/spells.json",
                    "items": f"catalogs/{version}/items.json",
                })
                archive.writestr(info["spells"], json.dumps(spell_records, ensure_ascii=False, separators=(",", ":")).encode("utf-8"))
                archive.writestr(info["items"], json.dumps(item_rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8"))
                catalogs.append(info)

            manifest = {
                "formatVersion": 2,
                "createdUtc": datetime.now(timezone.utc).isoformat(),
                "iconCount": len(seen),
                "catalogs": catalogs,
            }
            archive.writestr("manifest.json", json.dumps(manifest, ensure_ascii=False).encode("utf-8"))
        os.replace(temporary, args.output)
    finally:
        if legacy_stream is not None:
            legacy_stream.close()

    package_hash = file_sha(args.output)
    report = {
        **manifest,
        "package": str(args.output.resolve()),
        "packageBytes": args.output.stat().st_size,
        "packageSha256": package_hash,
        "missingIcons": forever_stats["missingIcons"],
        "foreverMissingSpellIconIds": forever_stats["missingSpellIconIds"],
        "foreverMissingItemIconIds": forever_stats["missingItemIconIds"],
        "coverage": {
            "Forever": forever_stats["coverage"],
            **({"Retail": retail_stats["coverage"]} if retail_stats else {}),
        },
    }
    if retail_stats:
        report["retailMissingIcons"] = retail_stats["missingIcons"]
        report["retailMissingSpellIconIds"] = retail_stats["missingSpellIconIds"]
        report["retailMissingItemIconIds"] = retail_stats["missingItemIconIds"]

    args.output.with_suffix(".report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")

    lines = [
        "# Shigure 两版数据包来源报告",
        "",
        f"生成时间（UTC）：{manifest['createdUtc']}",
        f"包格式：v2；大小：{report['packageBytes'] / 1024 / 1024:.2f} MiB",
        f"包 SHA-256：`{package_hash}`",
        "",
        "| 目录 | 构建 | 技能 | 物品 | 缺图技能 | 缺图物品 |",
        "| --- | --- | ---: | ---: | ---: | ---: |",
    ]
    for catalog in catalogs:
        ver = catalog["version"]
        if ver == "Forever":
            ms, mi = len(forever_stats["missingSpellIconIds"]), len(forever_stats["missingItemIconIds"])
        elif retail_stats:
            ms, mi = len(retail_stats["missingSpellIconIds"]), len(retail_stats["missingItemIconIds"])
        else:
            ms = sum(1 for r in retail_spells if not r["icon"])
            mi = sum(1 for r in retail_items if not r["icon"])
        lines.append(f"| {ver} | {catalog['build'] or '未知（原包完整导入）'} | {catalog['spellCount']:,} | {catalog['itemCount']:,} | {ms:,} | {mi:,} |")

    lines += [
        "",
        f"共享图标内容：{len(seen):,} 份。图标按字节内容 SHA-256 去重，名称和 ID 完整保留，缺图原因见同名 JSON 报告。",
        "",
        "## 数据来源",
        "",
    ]
    for catalog in catalogs:
        lines.append(f"### {catalog['version']}（{catalog['build'] or '原包导入'}）")
        lines.append("")
        for source in catalog["sources"]:
            if "url" in source:
                lines.append(f"- [{source['url']}]({source['url']})；SHA-256 `{source['sha256']}`" + (f"；{source['rows']:,} 条记录" if "rows" in source else ""))
            else:
                lines.append(f"- `{source.get('kind', 'unknown')}`；SHA-256 `{source['sha256']}`")
        lines.append("")
    lines += [
        "图标文件名来自同构建 `ManifestInterfaceData` 与 wowdev `community-listfile.csv`；缺少映射或 CDN 别名失效时读取对应版本的 Wowhead tooltip（Retail `dataEnv=1&locale=4`，Forever `dataEnv=16&locale=4`），图标内容来自 `wow.zamimg.com/images/wow/icons/large/`。",
    ]
    args.output.with_suffix(".report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"完成: {args.output}，大小 {report['packageBytes'] / 1024 / 1024:.2f} MiB，SHA-256 {package_hash}；共享图标 {len(seen):,}", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--retail-package", type=Path, default=None, help="可选：从旧版 Retail v1 数据包导入（不指定时从 wago.tools 构建 Retail）")
    parser.add_argument("--retail-build", default=_DEFAULT_RETAIL_BUILD, help="Retail 构建号，或 latest")
    parser.add_argument("--forever-build", default=_DEFAULT_FOREVER_BUILD, help="Forever 1.60.x 构建号，或 latest")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--cache", type=Path, default=Path("artifacts/game-data/sources"))
    parser.add_argument("--workers", type=int, default=12, choices=range(1, 25))
    parser.add_argument("--offline", action="store_true", help="只用既有缓存重建；缺少源表时失败，缺少图标时保留占位记录")
    build(parser.parse_args())
