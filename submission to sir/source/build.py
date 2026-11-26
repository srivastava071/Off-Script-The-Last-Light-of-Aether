"""Turn the four HTML documents into the PDFs in 'submission to sir', with page numbers.

    python build.py            (from this folder; uses Microsoft Edge in headless mode)
    python build.py report     (only the documents whose file name contains "report")

Registration numbers, mobile numbers and e-mails: fill them in team.json and run this again.
"""

import json
import subprocess
import sys
from pathlib import Path

import pymupdf as fitz  # PyMuPDF

HERE = Path(__file__).resolve().parent
OUT = HERE.parent
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"

DOCS = [
    ("1_monthly_progress_report.html", "1. Monthly Progress Report - November 2026.pdf", 1),
    ("2_patent_disclosure_form.html", "2. Patent - Invention Disclosure Form.pdf", 0),
    ("3_research_paper.html", "3. Research Paper (IEEE format).pdf", 0),
    ("4_final_report.html", "4. Final Capstone Report.pdf", 2),
]


def fill_team(html: str) -> str:
    """Replaces {{REG_n}}, {{MOB_n}} and {{EMAIL_n}} with values from team.json (blank lines until they are filled in)."""
    team = json.loads((HERE / "team.json").read_text(encoding="utf-8"))
    for i, m in enumerate(team["members"], 1):
        for key, field in (("REG", "registration"), ("MOB", "mobile"), ("EMAIL", "email")):
            value = m.get(field, "").strip()
            html = html.replace(f"{{{{{key}_{i}}}}}", value or '<span class="blank">&nbsp;</span>')
    return html


def render(src: Path, pdf: Path, skip_numbers: int) -> int:
    tmp = HERE / ("_build_" + src.name)
    tmp.write_text(fill_team(src.read_text(encoding="utf-8")), encoding="utf-8")
    raw = HERE / ("_build_" + pdf.stem + ".pdf")
    subprocess.run([EDGE, "--headless=new", "--disable-gpu", "--no-pdf-header-footer", "--virtual-time-budget=5000",
                    f"--print-to-pdf={raw}", tmp.as_uri()], check=True, capture_output=True)
    doc = fitz.open(raw)
    for i, page in enumerate(doc):
        if i < skip_numbers:
            continue
        r = page.rect
        text = str(i + 1 - skip_numbers)
        page.insert_text((r.width / 2 - 3 * len(text), r.height - 28), text, fontsize=10, fontname="times-roman")
    n = doc.page_count
    doc.save(pdf, garbage=4, deflate=True)
    doc.close()
    raw.unlink()
    tmp.unlink()
    return n


def main() -> None:
    only = sys.argv[1] if len(sys.argv) > 1 else ""
    for src, out, skip in DOCS:
        if only and only not in src:
            continue
        n = render(HERE / src, OUT / out, skip)
        print(f"{out}: {n} pages")


if __name__ == "__main__":
    main()
