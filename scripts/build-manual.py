#!/usr/bin/env python3
"""Builds USER-MANUAL-FA.md from the help files of the application, so the printed manual and the in-app help can never differ.

Usage: python3 scripts/build-manual.py
"""
import pathlib
import re

ROOT = pathlib.Path(__file__).resolve().parent.parent
HELP = ROOT / "src" / "AccountingERP.Presentation.Wpf" / "Help"
version = re.search(r"<Version>([^<]+)</Version>", (ROOT / "Directory.Build.props").read_text(encoding="utf-8")).group(1)

topics = []
for path in sorted(HELP.glob("*.txt")):
    head, _, body = path.read_text(encoding="utf-8").lstrip("\ufeff").replace("\r\n", "\n").partition("\n---\n")
    fields = dict(line.split(":", 1) for line in head.splitlines() if ":" in line)
    topics.append((int(fields["order"].strip()), fields["group"].strip(), fields["title"].strip(), body.strip()))
topics.sort(key=lambda item: (item[0], item[2]))

groups = []
for _, group, _, _ in topics:
    if group not in groups:
        groups.append(group)

out = [
    "# راهنمای کاربر — نرم\u200cافزار حسابداری (نسخهٔ %s)" % version,
    "",
    "این راهنما همان مطالب «مرکز آموزش» داخل برنامه است (کلید F1). با اسکریپت `scripts/build-manual.py` از روی فایل\u200cهای پوشهٔ "
    "`src/AccountingERP.Presentation.Wpf/Help` ساخته می\u200cشود؛ برای اصلاح یک مطلب، همان فایل را ویرایش کنید و اسکریپت را دوباره اجرا کنید.",
    "",
    "## فهرست",
    "",
]
for group in groups:
    out.append("- **%s**: " % group + "، ".join(title for _, g, title, _ in topics if g == group))
out.append("")

for group in groups:
    out += ["## " + group, ""]
    for _, g, title, body in topics:
        if g != group:
            continue
        out += ["### " + title, ""]
        for line in body.splitlines():
            out.append("#### " + line[3:] if line.startswith("## ") else line)
        out.append("")

(ROOT / "USER-MANUAL-FA.md").write_text("\n".join(out).rstrip("\n") + "\n", encoding="utf-8")
print("USER-MANUAL-FA.md: %d topics, %d groups" % (len(topics), len(groups)))
