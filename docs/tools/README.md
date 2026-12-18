# docs/tools

## Overview
Builds the CENG 407 Literature and Technology Review PDF from its Markdown source with
ReportLab. It adds a cover page from metadata, a table of contents and PDF bookmarks,
styled tables and one vector diagram drawn in place of the Mermaid block.

## Interface
- `build_literature_review.py`: run as `python docs/tools/build_literature_review.py`. It takes no arguments. Prints `PDF: <path>` and `Tables: <n>; vector diagrams: 1; references: 31` (`build_literature_review.py:262-265`).
- Inputs (repo root = `Path(__file__).resolve().parents[2]`, `:18`): `docs/LITERATURE_AND_TECHNOLOGY_REVIEW.md` (`:19`), `docs/report-metadata.json` (`:21`), `docs/assets/cankaya-university-logo.png` (`:206`), and Windows fonts `C:/Windows/Fonts/{times,timesbd,timesi,timesbi,calibri,calibrib}.ttf` (`:23-26`).
- Internal helpers: `normalize`, `inline`, `slug`, `ReviewDoc(BaseDocTemplate)`, `heading`, `diagram`, `make_table` (`:82-205`).
- Python dependency: `reportlab`.

## Invariants
- `report-metadata.json` must agree with the Markdown: `repositoryUrl` and every member `number` and `name` must appear in the text, or an assertion fails (`build_literature_review.py:194-197`).
- The Markdown must contain `## Abstract`; only the text from there onward is rendered (`build_literature_review.py:222-223`). A `## References` heading starts a new page and switches to reference styling (`:235`).
- Only Windows is supported: the font paths are hard-coded to `C:/Windows/Fonts`.

## Side Effects
- WRITE: docs/tools/build_literature_review.py:262 | mkdir -p (exists already) | `docs/`
- WRITE: docs/tools/build_literature_review.py:263 | ReportLab `multiBuild` PDF (overwrites) | `docs/LITERATURE_AND_TECHNOLOGY_REVIEW.pdf`
- No network or process launches.

## Verification
- Run: `python docs/tools/build_literature_review.py` (regenerates the tracked PDF; review the diff before committing).
