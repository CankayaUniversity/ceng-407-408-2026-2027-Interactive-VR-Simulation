# projects

## Overview
The Dashboard: an environment gallery (one card per entry in
`../environments/registry.ts`) and a list of local "project records" (name and
notes only) with create, rename and delete dialogs. Project records are not linked
to environment training data.

## Interface
- `Project` (`types.ts:1`): `{ id, name, description, createdAt, updatedAt }` (ISO date strings).
- `useProjects()` (`useProjects.ts:28`): returns `{ projects, error, save(next: Project[]): boolean }`.
- `STORAGE_KEY = 'workplace-studio.projects.v1'` (`useProjects.ts:4`).
- `Dashboard` (`Dashboard.tsx:33`): props `projects, headingRef, onCreate, onExplore, onOpen, onRename, onDelete`.
- `EnvironmentGallery` (`EnvironmentGallery.tsx:31`): `onExplore(key: EnvironmentKey)`.
- `ProjectDialog` (`ProjectDialog.tsx:12`): modal `<dialog>`; `mode: 'create' | 'rename' | 'delete'`; `onSubmit(name, description) => boolean`.

## Invariants
- Stored data must be an array of valid projects with unique ids: non-empty id, trimmed name of 1-100 chars, description <= 500 chars, parseable dates (`useProjects.ts:6-14`, `:21`).
- If stored data cannot be read, the list starts empty and `save` refuses to write, so the original value is kept (`useProjects.ts:23-25`, `:33`).
- State changes only after `localStorage.setItem` succeeds (`useProjects.ts:35-38`).
- Dialog name is trimmed; an all-space name is rejected (`ProjectDialog.tsx:33-36`). Ids come from `crypto.randomUUID()` in `../../app/App.tsx:53`.

## Side Effects
- WRITE: web-editor/src/features/projects/useProjects.ts:35 | JSON array of all `Project` records (create/rename/delete via `App.tsx:59`) | browser localStorage key `workplace-studio.projects.v1`
- Reads localStorage once on mount (`useProjects.ts:18`).
- Network GET of preview images `/previews/environments/<environment id>.jpg` and `-640.jpg` from `web-editor/public/previews/environments/` (`EnvironmentGallery.tsx:7-12`); a fallback card is shown on error.
- `dialog.showModal()` / `close()` and focus restore (`ProjectDialog.tsx:20-29`).

## Verification
- Run (from `web-editor/`): `npm run build` and `npm run lint`. No unit test covers this folder.
