# src

## Overview
Source root of the Workplace Studio web editor (React 19 + TypeScript + Babylon.js 9).
`main.tsx` mounts `App` into `#root` under `StrictMode` and loads the global stylesheet.
`styles/` holds CSS only.

## Interface
- `main.tsx`: `createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>)` (`main.tsx:6-10`); imports `./app/App.tsx` and `./styles/index.css`.
- app: [./app/README.md](./app/README.md) - React shell, view switching, preparation screen, error boundary.
- features: [./features/README.md](./features/README.md) - environments, mascot and projects feature modules.

## Invariants
- `StrictMode` runs effects twice in development. The Babylon components defer engine creation for this reason (see `features/environments` and `features/mascot`).
- `tsconfig.app.json` compiles only `src` with `strict`, `noUnusedLocals`, `noUnusedParameters`, `erasableSyntaxOnly` and `noEmit` (`tsconfig.app.json:16-26`).

## Side Effects
- None in `main.tsx` beyond mounting the DOM tree. Browser storage and network loads are listed in the child READMEs.

## Verification
- Run (from `web-editor/`): `npm run build`, `npm run lint`, `node --experimental-strip-types --test tests/*.test.ts`.
