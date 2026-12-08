"""Append-only entry writer for the permanent Platformer3D Word records.

Usage:
    python Documentation/tools/append_docx_entry.py <entry.json> [<entry2.json> ...]

entry.json:
{
  "doc": "Documentation/Game_Functionality_Register.docx",
  "prefix": "GFR",                      # entry ID prefix; next free number is assigned
  "title": "Turret enemy implemented",  # heading text after the ID
  "fields": [["Date/time", "..."], ["Feature", "..."]],   # Field/Value detail table
  "paragraphs": ["optional free text", "..."],            # optional, after the table
  "register_row": ["{id}", "2026-11-20", "Turret", "..."] # optional: appended to the document's
                                                          # first table (the register index);
                                                          # "{id}" is replaced with the new ID
}

Safety (append-only policy, Documentation/CLAUDE.md):
  1. The document must exist and open; it is never recreated.
  2. A timestamped backup goes to Documentation/backups/ before any change.
  3. New content is only appended at the end of the body (plus one row added to the register table).
  4. The saved file is re-opened and every pre-existing paragraph and table-cell text is checked to
     still be present, in order, before the original is replaced. On any failure the original is kept.
"""
import datetime
import json
import os
import re
import shutil
import sys

import docx
from docx.table import Table
from docx.text.paragraph import Paragraph

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


def all_texts(document):
    """Every paragraph and table-cell text in body order (nested cells included once per cell)."""
    out = []
    for child in document.element.body.iterchildren():
        tag = child.tag.rsplit("}", 1)[-1]
        if tag == "p":
            out.append(Paragraph(child, document).text)
        elif tag == "tbl":
            for row in Table(child, document).rows:
                seen = set()
                for cell in row.cells:
                    if id(cell._tc) in seen:
                        continue
                    seen.add(id(cell._tc))
                    out.append(cell.text)
    return out


def next_id(texts, prefix):
    nums = [int(m) for t in texts for m in re.findall(rf"\b{re.escape(prefix)}-(\d{{3,}})\b", t)]
    return f"{prefix}-{(max(nums) + 1 if nums else 1):03d}"


def is_subsequence(old, new):
    it = iter(new)
    return all(any(o == n for n in it) for o in old)


def append_entry(spec):
    path = spec["doc"] if os.path.isabs(spec["doc"]) else os.path.join(ROOT, spec["doc"])
    if not os.path.isfile(path):
        raise SystemExit(f"STOP: {path} is missing. Not recreating it (append-only policy).")
    try:
        document = docx.Document(path)
    except Exception as exc:  # corrupted
        raise SystemExit(f"STOP: {path} cannot be opened ({exc}). Not recreating it.")

    before = all_texts(document)
    entry_id = next_id(before, spec["prefix"])

    stamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
    backup_dir = os.path.join(os.path.dirname(path), "backups")
    os.makedirs(backup_dir, exist_ok=True)
    base = os.path.splitext(os.path.basename(path))[0]
    backup = os.path.join(backup_dir, f"{base}_{stamp}_{entry_id}.docx")
    shutil.copy2(path, backup)

    if spec.get("register_row") and document.tables:
        table = document.tables[0]
        cells = table.add_row().cells
        values = [str(v).replace("{id}", entry_id) for v in spec["register_row"]]
        for i, cell in enumerate(cells):
            cell.text = values[i] if i < len(values) else ""

    document.add_heading(f"{entry_id} — {spec['title']}", level=1)
    fields = spec.get("fields") or []
    if fields:
        table = document.add_table(rows=1, cols=2)
        try:
            table.style = "Table Grid"
        except KeyError:
            # This document has no "Table Grid" style; add borders directly instead.
            from docx.oxml import OxmlElement
            from docx.oxml.ns import qn
            tblPr = table._tbl.tblPr
            borders = OxmlElement("w:tblBorders")
            for edge in ("top", "left", "bottom", "right", "insideH", "insideV"):
                el = OxmlElement(f"w:{edge}")
                el.set(qn("w:val"), "single")
                el.set(qn("w:sz"), "4")
                el.set(qn("w:color"), "808080")
                borders.append(el)
            tblPr.append(borders)
        table.rows[0].cells[0].text = "Field"
        table.rows[0].cells[1].text = "Value"
        for key, value in fields:
            row = table.add_row().cells
            row[0].text = str(key)
            row[1].text = str(value).replace("{id}", entry_id)
    for para in spec.get("paragraphs") or []:
        document.add_paragraph(str(para).replace("{id}", entry_id))

    tmp = path + ".tmp.docx"
    document.save(tmp)
    after = all_texts(docx.Document(tmp))
    if not is_subsequence(before, after) or not any(entry_id in t for t in after):
        os.remove(tmp)
        raise SystemExit(f"STOP: verification failed for {path}; original kept, backup at {backup}.")
    os.replace(tmp, path)
    return entry_id, backup, len(before), len(after)


if __name__ == "__main__":
    if len(sys.argv) < 2:
        raise SystemExit(__doc__)
    for arg in sys.argv[1:]:
        with open(arg, encoding="utf-8") as fh:
            data = json.load(fh)
        for spec in data if isinstance(data, list) else [data]:
            eid, bak, n0, n1 = append_entry(spec)
            print(f"{os.path.basename(spec['doc'])}: appended {eid} (texts {n0} -> {n1}); backup {os.path.basename(bak)}")
