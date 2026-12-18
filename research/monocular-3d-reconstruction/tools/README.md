# research/monocular-3d-reconstruction/tools

## Overview
Local publication aids for the monocular 3D reconstruction research archive. They audit
the archive for privacy and scope, regenerate the experiment ledger from aggregate
results, render the Markdown to HTML, and serve a local preview. All three scripts set
the repo root to `Path(__file__).resolve().parents[3]`. The archive folder is
`research/monocular-3d-reconstruction`, and local scratch output goes to the repo-root
`.local/` folder.

## Interface
- `audit_archive.py`: `python research/monocular-3d-reconstruction/tools/audit_archive.py`. It prints a JSON receipt and exits with code 1 if any check fails (`audit_archive.py:69`, `:80`).
- `render_preview.py`: `python research/monocular-3d-reconstruction/tools/render_preview.py`. Needs `markdown-it-py`; uses `bs4` only when a matching `.local/github-render-check.json` exists (`render_preview.py:4`, `:37-48`).
- `preview.py [--port 8093]`: local HTTP preview server (`preview.py:64-67`). Routes (`preview.py:21-62`): `GET /` (rendered README), `/local-runtime/mermaid.min.js`, `/review` (private image candidates from `.local/private-review.json`), `/private/<id>/<index>`, `/research/monocular-3d-reconstruction/*` (`.md` as pre-rendered HTML; `.svg`/`.json`; approved PNGs only). `POST` returns 405.

## Invariants
- Rasters: every `.png` in the archive must be listed in `assets/approved/APPROVAL.json` with a matching SHA-256 and dimensions, and must carry no `eXIf`/`iTXt`/`tEXt`/`zTXt` chunks (`audit_archive.py:15-28`).
- Other allowed file types are `.md .svg .json .py` (plus `.gitignore`); every file must be <= 1,000,000 bytes (`audit_archive.py:11`, `:29-31`).
- SVGs must not contain `image`, `script` or `foreignObject`, or external `href` (`:33-38`). Text files must not contain `X:\Users` / `X:\Windows` paths or token or private-key patterns (`:39-42`).
- Repo-root `README.md` anchors and local links must resolve (`:43-54`).
- `data/results.json` must hold the fixed aggregate counts (235/364 registered, 38 and 82 for the 128-frame controls, 33 training and 6 held-out views) (`:55-58`).
- `preview.py` binds only to `127.0.0.1`. It serves research files only inside the archive folder, and PNGs only from `assets/approved/` when the hash matches (`preview.py:47-60`, `:67`). It sends `Cache-Control: no-store` and a strict CSP (`:17-19`).
- `audit_archive.py` writes `.local/archive-audit.json` without creating `.local/`. Run `render_preview.py` first (it creates `.local/`), or the audit fails at `:68`.

## Side Effects
- WRITE: research/monocular-3d-reconstruction/tools/audit_archive.py:63 | SVG provenance list (file, kind, sha256) | `research/monocular-3d-reconstruction/assets/PROVENANCE.json`
- WRITE: research/monocular-3d-reconstruction/tools/audit_archive.py:68 | audit receipt JSON | `.local/archive-audit.json` (repo root)
- WRITE: research/monocular-3d-reconstruction/tools/audit_archive.py:78-79 | provenance and receipt rewritten with approved-raster entries (only when `APPROVAL.json` exists) | `research/monocular-3d-reconstruction/assets/PROVENANCE.json`, `.local/archive-audit.json`
- WRITE: research/monocular-3d-reconstruction/tools/render_preview.py:5 | mkdir -p | `.local/`
- WRITE: research/monocular-3d-reconstruction/tools/render_preview.py:24 | regenerated experiment ledger Markdown (tracked file, overwritten) | `research/monocular-3d-reconstruction/technical/EXPERIMENTS.md`
- WRITE: research/monocular-3d-reconstruction/tools/render_preview.py:49 | rendered repo-root README HTML | `.local/readme-rendered.html`
- WRITE: research/monocular-3d-reconstruction/tools/render_preview.py:51-52 | mkdir + HTML of every `*.md` in the archive | `.local/documents/research/monocular-3d-reconstruction/**/*.html`
- WRITE: research/monocular-3d-reconstruction/tools/render_preview.py:53 | render receipt (renderer, README SHA-256) | `.local/local-render.json`
- HTTP server: `preview.py` `ThreadingHTTPServer` on `127.0.0.1:8093` by default (`preview.py:65-67`). `/private/...` reads arbitrary file paths listed in `.local/private-review.json` (`:44-45`); it does not write.
- No network access; `preview.py` loads Mermaid only from `.local/mermaid.min.js` (`:26-28`).

## Verification
- Run: `python research/monocular-3d-reconstruction/tools/render_preview.py`, then `python research/monocular-3d-reconstruction/tools/audit_archive.py` (exit code 0 means passed).
