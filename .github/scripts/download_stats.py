"""Weekly download log for Workshop Manager's releases.

Reads the download count of every published release from the GitHub API and
appends one row per release to downloads.csv, then rewrites README.md with an
overview: the counts now, the stable releases, and the growth since the last
run. GitHub keeps these counts for good, but shows no history - this log is
the history.

Counts are downloads, not installations: the app's own updater downloads the
release too, so a release's count includes everyone who took the update, and
repeated downloads count twice.

Usage: download_stats.py <repo> <output-dir>
Needs GH_TOKEN (or GITHUB_TOKEN) for the API; only reads.
"""

import csv
import datetime
import json
import os
import sys
import urllib.request


def releases(repo, token):
    """Every published (non-draft) release, page by page."""
    page, found = 1, []
    while True:
        request = urllib.request.Request(
            f"https://api.github.com/repos/{repo}/releases?per_page=100&page={page}",
            headers={"Accept": "application/vnd.github+json", "User-Agent": "download-stats",
                     **({"Authorization": f"Bearer {token}"} if token else {})})
        with urllib.request.urlopen(request, timeout=30) as response:
            batch = json.load(response)
        if not batch:
            return found
        found += [r for r in batch if not r.get("draft")]
        page += 1


def version_key(tag):
    """Sort key for tags like v1.4.0, v1.4.0-rc.2, v1.3.1-beta.15."""
    core, _, pre = tag.lstrip("v").partition("-")
    numbers = [int(p) if p.isdigit() else 0 for p in core.split(".")]
    if not pre:
        return (numbers, 1, [])
    parts = [(0, int(p), "") if p.isdigit() else (1, 0, p) for p in pre.split(".")]
    return (numbers, 0, parts)


def main():
    repo, out = sys.argv[1], sys.argv[2]
    token = os.environ.get("GH_TOKEN") or os.environ.get("GITHUB_TOKEN") or ""
    today = datetime.date.today().isoformat()

    rows = []
    for r in releases(repo, token):
        rows.append({
            "date": today,
            "tag": r["tag_name"],
            "kind": "pre-release" if r.get("prerelease") else "stable",
            "downloads": sum(a.get("download_count", 0) for a in r.get("assets", [])),
        })
    rows.sort(key=lambda r: version_key(r["tag"]))

    os.makedirs(out, exist_ok=True)
    log = os.path.join(out, "downloads.csv")

    # The last run's counts, for the growth column
    previous, previous_date = {}, None
    if os.path.exists(log):
        with open(log, newline="", encoding="utf-8") as f:
            history = list(csv.DictReader(f))
        dates = sorted({h["date"] for h in history if h["date"] != today})
        if dates:
            previous_date = dates[-1]
            previous = {h["tag"]: int(h["downloads"]) for h in history if h["date"] == previous_date}
        # One run per day: a second run the same day replaces the first
        history = [h for h in history if h["date"] != today]
    else:
        history = []

    with open(log, "w", newline="", encoding="utf-8") as f:
        writer = csv.DictWriter(f, fieldnames=["date", "tag", "kind", "downloads"], lineterminator="\n")
        writer.writeheader()
        writer.writerows(history + rows)

    total = sum(r["downloads"] for r in rows)
    total_before = sum(previous.values()) if previous else None

    def growth(now, before):
        return "" if before is None else f"+{now - before}"

    lines = [
        "# Workshop Manager downloads",
        "",
        f"Updated {today} by the weekly workflow. Counts are downloads of the release files on GitHub, "
        "not installations: the app's updater downloads a release too, so a release's count includes "
        "everyone who took the update, and repeated downloads count twice.",
        "",
        f"**Total: {total}**" + (f" ({growth(total, total_before)} since {previous_date})" if previous_date else ""),
        "",
        "## Stable releases",
        "",
        "| Release | Downloads | Since last run |",
        "|---|---:|---:|",
    ]
    for r in reversed([r for r in rows if r["kind"] == "stable"]):
        lines.append(f"| {r['tag']} | {r['downloads']} | {growth(r['downloads'], previous.get(r['tag'])) if previous_date else ''} |")
    pre = [r for r in rows if r["kind"] != "stable"]
    lines += [
        "",
        f"Pre-releases (betas and release candidates): {sum(r['downloads'] for r in pre)} downloads "
        f"across {len(pre)} builds.",
        "",
        "The full history, one row per release and run, is in [downloads.csv](downloads.csv).",
        "",
    ]
    with open(os.path.join(out, "README.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines))

    print(f"{len(rows)} releases, {total} downloads" + (f", {growth(total, total_before)} since {previous_date}" if previous_date else ""))


if __name__ == "__main__":
    main()
