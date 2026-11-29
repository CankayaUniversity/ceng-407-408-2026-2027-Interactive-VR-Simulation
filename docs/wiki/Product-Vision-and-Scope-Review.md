# Product Vision & Scope — Source Review

**Review date:** 29 November 2026

**Purpose:** establish the evidence and unresolved issues behind the English Product Vision & Scope draft. This is a review companion, not an additional approved product specification or a proposed public wiki page.

## Review baseline

- Application repository: `CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation`, `main` at `1b6cde3934e660685bb85df6ce767c9890f6da7b`.
- Live wiki: `ab3156f8947c26e591947fd3adcb079878fd113d`; Home and the existing Literature and Technology Review. Remote references were refreshed before editing; the unpublished local wiki draft was not mistaken for live content.
- Existing PR #2: documentation draft at `f482afd64b5e3e2948dff016fd2907e7855985ff` before this revision. Its broader draft pages were reviewed as proposals, not evidence of completed product features.
- Published reconstruction research: `a2041ebca55b1577b54974bff3499b114f4c37d7`, on `research/monocular-3d-reconstruction`.
- Project instructions: local `AGENTS.md`, current `web-editor/AGENTS.md`, contribution and publishing guidance. The user's explicit English-language instruction governs this deliverable.

## Sources inspected

Application README, PROJECT_ARCHITECTURE, desktop usage/architecture and validation records; current DesktopBootstrap, DesktopNavigation, LocalSceneLoader, TrainingData, ProjectStore and navigation tests. The earlier web prototype's registry/types, editor storage, project storage, application composition and technical documentation were also compared.

For research, the published METHODS, EXPERIMENTS, LIMITATIONS_AND_NEXT and REPRODUCIBILITY records were compared with the local research copies and selected original metric fields. No private media or raw pose data is included in this review.

## Discrepancies and recommended treatment

### 1. Web-first descriptions versus the desktop baseline

The older web README and historical sections of PROJECT_ARCHITECTURE describe browser/WebGL delivery. The latter's dated update explicitly identifies the transition to native desktop. The current README and desktop sources corroborate that transition.

**Treatment:** describe Unity desktop as the current foundation and preserve the web prototype as a separate earlier implementation. Do not infer feature parity, automatic record migration, or completed browser/native interoperability. This follows an already documented transition; it does not introduce an engine or deployment decision.

### 2. Walking in different implementations

The earlier Babylon implementation constrains movement to a reference floor and coarse bounds; it does not provide full wall/equipment collision. Current DesktopNavigation uses CharacterController movement and gravity, LocalSceneLoader adds MeshCollider geometry, and the recorded hospital tests cover grounding and bounded movement. The cockpit still uses free-camera exploration and has documented geometry/physics limitations.

**Treatment:** retain bounded hospital walking under Current Capabilities. Keep navigation through physically accessible real-world regions under Target Scope and evaluate it against an agreed route. Do not equate free-camera access or one successful floor test with complete reachability.

### 3. Nursing device interactions in the literature report

The Literature and Technology Review, section 8.3, describes basic monitor, pump, bed and nurse-call interactions as existing. The reviewed current desktop data and UI support areas, viewpoints and textual hotspots; the complete four-device behavior implementation could not be substantiated in that baseline. The repository tree was also checked for corresponding device sources. This does not prove that the work never existed in another branch or local project.

**Unresolved:** identify the implementation branch/commit, scene, device behaviors and validation corresponding to that statement. Until then, list the devices as pilot candidates and their behavior as a target. The English product document explicitly discloses this discrepancy. The historical literature report was not rewritten to conceal it.

### 4. Product aspirations in the README versus demonstrated features

The README's broad product summary refers to cross-platform VR training and embedded video guides, while its implementation status states that headset and AI integrations remain absent. Current desktop information points contain textual fields; a completed multimedia authoring workflow is not established.

**Treatment:** preserve multi-domain training, common desktop/VR content and supporting learning material as product goals. Do not claim a verified multimedia lesson editor, assessment system, conversational assistant, or tested support for multiple operating systems.

### 5. Reconstruction experiments versus an integrated application

The research demonstrates local inference/export, matched camera/rendering comparisons, and registration experiments. Its limitations explicitly exclude validated GLB conversion, Unity integration, physical accuracy and real-headset performance. The literature report's end-to-end benchmarking statement is not contradicted by later component experiments: those experiments did not complete the capture-to-training chain.

**Treatment:** summarize component feasibility without importing benchmark numbers as product requirements. Preserve independence/coverage limitations. Treat a hybrid asset workflow as a candidate requiring evaluation, and keep the vision independent of any named algorithm or model.

### 6. Local-only implementation versus planned processing choice

The current local file loader rejects external asset downloads. The existing literature review nevertheless includes both local and explicitly selected online AI processing as project targets.

**Treatment:** distinguish asset loading from reconstruction job execution. Keep processing choice in Target Scope without selecting a provider, service architecture or hardware budget. Institution-controlled processing remains a feasibility option. No backend or AI implementation is authorized by this documentation change.

## Continuity for subsequent documents

Objectives O1–O6 and criteria SC1–SC6 identify environment generation, instructor authoring, first-person accessibility, equipment activities, common desktop/VR content, persistence and processing transparency. Later planning and requirements can reference them without adopting the earlier PR's provisional task dates or requirement identifiers as approved decisions.

Future Extensions are explicitly conditional. Numerical thresholds, device inventories, evaluation participants, provider selection and detailed equipment semantics remain open decisions; this revision does not silently settle them.

## Change and publication boundary

Only the English Product Vision & Scope and its review navigation/companion are being revised. The earlier Project Plan, Requirements and Architecture, research wiki draft, Home and literature draft remain deferred and unchanged by this revision. No application source, asset, storage schema or research result changes.

The live wiki is unchanged. Approval of the content plan authorized preparation of this draft; it is not represented as review of the final wording. A later wiki transfer must include only the reviewed Product Vision & Scope and a necessary Home link, after checking for concurrent wiki changes. PR merge does not itself publish wiki pages.

## Validation boundary

Source comparison is not a new runtime acceptance test. Historical Unity results remain dated historical evidence. No new Unity build, headset session, user study, inference or Gaussian training was performed for this document. Document structure, links and the exact changed-file set are checked separately; current command results are recorded in the local review report.

## Evidence links

- [Current application and desktop sources](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/tree/1b6cde3934e660685bb85df6ce767c9890f6da7b/Assets/_Project/Desktop)
- [Desktop setup and limitations](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/1b6cde3934e660685bb85df6ce767c9890f6da7b/docs/DESKTOP_APP.md)
- [Recorded hospital navigation validation](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/1b6cde3934e660685bb85df6ce767c9890f6da7b/docs/DESKTOP_VALIDATION_2026_11_14.md)
- [Live literature review](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/wiki/Literature-and-Technology-Review)
- [Pinned research records](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/tree/a2041ebca55b1577b54974bff3499b114f4c37d7/research/monocular-3d-reconstruction/technical)
- [English Product Vision & Scope](Product-Vision-and-Scope.md)
