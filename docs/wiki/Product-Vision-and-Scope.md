# Product Vision & Scope

**Workplace Studio — Interactive VR Simulation**

**Çankaya University · CENG 407–408 · 2026–2027**

**Status:** Review draft · **Evidence reviewed:** 29 November 2026

## 1. Project Overview

Workplace Studio is a platform for turning real-world workplaces into editable, interactive training environments. It connects the generation or acquisition of a digital environment with instructor authoring and a first-person training experience.

The intended product workflow is:

**Real-world Environment → 3D Environment Generation → Workplace Studio Editor → Interactive Simulation → Training Experience**

Photographs and video provide one route into this workflow. Existing, appropriately licensed 3D models provide another and should remain usable independently of the reconstruction method. Both routes require content review and preparation before the environment is used for training.

The platform is intended to accommodate different sectors and workplace layouts through reusable environment and training concepts. Nursing orientation in a patient room is the initial pilot used to develop and evaluate these concepts. It does not define the full range of workplaces the product may eventually support.

This document establishes the product-level baseline for subsequent project planning, software requirements, architecture, implementation, and testing. It distinguishes demonstrated foundations from graduation-project targets and optional extensions. Detailed implementation choices and numerical acceptance thresholds belong in later documents once they have been agreed and supported by evidence.

## 2. Problem Statement

Workplace training involves more than recognizing a room or viewing a model. Learners need to understand where equipment is located, what it is used for, which actions are relevant, and how those actions relate to an activity. Instructors need to prepare and maintain this context without rebuilding an entire simulation for each workplace.

A reconstructed scene can reproduce visible appearance while lacking reliable scale, complete surfaces, separate equipment components, or interaction behavior. A collection of ready-made models presents a similar authoring problem: geometry alone does not explain what should be taught or how the learner should be guided.

The project therefore addresses the gap between obtaining a digital representation of a workplace and using it as an instructor-controlled training experience. It investigates whether a reusable workflow can make this transition practical while preserving the distinction between visual reconstruction, environment preparation, equipment behavior, and educational content. Reduced authoring effort and improved learning are outcomes to evaluate, rather than established benefits of the current prototype.

## 3. Product Vision

Workplace Studio aims to enable instructors to transform a captured or modeled workplace into an interactive learning environment that learners can explore from a first-person perspective on a desktop and, through the planned VR implementation, in a headset.

The instructor remains responsible for the educational purpose and reviewed content. AI-assisted reconstruction contributes to environment creation; it does not automatically determine equipment functions, generate authoritative procedures, or establish that an environment is ready for training.

The editor is the connection between the digital environment and the learning experience. It should let instructors organize spaces, identify relevant equipment, attach explanations and supporting material, and define guided activities. Desktop and VR delivery should use common training content and activity meaning, with interaction and presentation adapted to each medium.

Natural navigation is part of this vision. Within the prepared training environment, learners should be able to move through regions that are physically accessible in the corresponding real workplace. Achieving this requires reviewed scale, usable surfaces, appropriate collision geometry, and suitable movement behavior. A visually plausible reconstruction or an unrestricted free camera does not establish that this goal has been achieved.

## 4. Product Objectives

The following identifiers provide references for later documentation without prescribing a detailed software design.

- **O1 — Connect workplace capture to training preparation.** Develop a bounded photo/video-based reconstruction workflow whose outputs can be reviewed and prepared for the editor, while retaining a ready-made-model input route.
- **O2 — Support instructor authoring.** Enable instructors to organize environments, equipment-related information, and learning content through reusable editing concepts.
- **O3 — Provide credible first-person exploration.** Support orientation and movement through reviewed, physically accessible regions of a prepared environment, with clear separation from authoring tools such as free-camera inspection.
- **O4 — Enable meaningful equipment interaction.** Connect selected equipment actions with guided activities, expected outcomes, and instructor-approved feedback.
- **O5 — Maintain common educational content across delivery modes.** Extend the desktop foundation to VR while preserving the meaning of the environment, equipment actions, and learning objectives.
- **O6 — Produce a traceable and evaluable workflow.** Preserve project content, document preparation and processing boundaries, and evaluate technical behavior and user tasks with evidence appropriate to each claim.

These objectives do not commit the team to a particular reconstruction model, service provider, headset, user capacity, performance figure, or unconfirmed delivery date.

## 5. Target Users and Stakeholders

**Instructors and subject-matter experts** prepare environments, select relevant equipment, write or review explanations, and define the activities learners should complete. In the nursing pilot, domain review is needed to ensure that the selected activities and simplified equipment representations match the intended orientation objectives.

**Learners and workplace newcomers** explore the environment, locate equipment, consult contextual information, and carry out guided simulated activities. Their needs include understandable controls, clear feedback, readable information, and navigation appropriate to the workplace and delivery medium.

**Institutions and technical maintainers** provide or approve assets, captured media, computing resources, and distribution arrangements. Their concerns include content ownership, data location, maintainability, and the practical requirements of running the chosen workflow.

**The project team, academic advisor, and evaluators** use the product baseline to maintain consistency between scope, requirements, implementation, and reported results. Planned capabilities must remain distinguishable from completed and tested work.

## 6. Product Scope

### 6.1 Current Capabilities

The current product foundation is the Unity desktop application under `Assets/_Project/Desktop`. The capabilities below are supported by inspection of the identified source baseline and the repository's recorded desktop validation. Those records describe earlier checks in a specific environment; this document does not report a new Unity execution or complete acceptance test. [Desktop source and usage](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/1b6cde3934e660685bb85df6ce767c9890f6da7b/docs/DESKTOP_APP.md), [recorded validation](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/1b6cde3934e660685bb85df6ce767c9890f6da7b/docs/DESKTOP_VALIDATION_2026_11_14.md).

- Opening supported, self-contained local GLB environments, including the existing hospital and cockpit examples.
- Organizing hierarchical areas, saving inspection viewpoints, and creating and editing surface-linked information points with titles and text.
- Previewing the authored areas and information points through contextual information and saved-view navigation.
- First-person desktop controls, with walking supported by character movement and model collision geometry in the hospital case, and a separate free-camera mode. The recorded hospital-floor checks demonstrate a bounded walking case; they do not establish complete real-world reachability or collision correctness for every imported environment.
- Saving and reopening local project folders, with model integrity checks and preservation of previous manifest data.

The earlier React/TypeScript/Babylon.js prototype remains under `web-editor/`. It provides evidence of the project's shared-editor and annotation approach, but its browser storage and simplified walking behavior are distinct from the Unity implementation. Automatic transfer of browser records into the desktop application has not been established.

Current authoring is centered on areas, viewpoints, and textual information points. It must not be described as a completed equipment-behavior editor, multimedia lesson editor, or assessment system. The visual Piko mascot also does not establish a conversational or instructional AI capability.

### 6.2 Target Scope

The graduation-project target is an integrated, bounded demonstration of the product workflow, including:

- **Environment generation and acquisition:** photographs or video as inputs to a selected reconstruction workflow, alongside the use of existing licensed 3D assets. Generated results must be reviewed and prepared before training use.
- **Environment and equipment authoring:** instructor control over spatial organization, the inclusion and configuration of selected equipment assets, information points, and associated training content. This does not imply a full general-purpose 3D modeling tool or automatic separation of every device in a room scan.
- **First-person exploration:** desktop navigation through prepared, physically accessible regions, with reviewed floor, scale, and collision behavior. VR navigation must address comfort and input separately while supporting the same educational purpose.
- **Equipment interaction and guided activities:** explicit actions for selected equipment, short instructor-defined activities, expected outcomes, and relevant feedback. Contextual help should use reviewed instructional content.
- **Common content for desktop and VR:** the same environment and educational meaning, presented through controls and interfaces appropriate to each mode. Existing data compatibility is a starting point, not proof of completed cross-client synchronization.
- **Persistence and review:** saving and reopening authored content, previewing the learner experience, and recording the activity outcomes needed for the bounded pilot.
- **Processing choice:** development toward local and explicitly selected online reconstruction processing, consistent with the existing literature review. An institution-controlled service remains an option subject to feasibility. The provider, infrastructure, and detailed service architecture are not fixed here; local work should not silently fall back to an external destination.

Photo/video reconstruction, equipment activity authoring, and headset delivery remain targets even though they are not complete in the reviewed desktop baseline. Research prototypes and partial foundations do not change their status into finished product capabilities.

### 6.3 Future Extensions

Potential extensions beyond the minimum graduation demonstration include additional sector-specific training packages, broader equipment libraries and behavior coverage, advanced learning analytics or institutional learning-system integration, simultaneous multi-user activities, and generative conversational assistance.

These are candidates for separate scope decisions. They are not approved delivery commitments, and their inclusion here does not authorize implementation. Extensibility to other sectors is an architectural and product objective; delivering fully evaluated training for multiple sectors is not required to validate the first pilot.

## 7. Pilot Use Case

The initial pilot is introductory orientation to a patient room and common nursing equipment. It gives the team a concrete setting for evaluating environment preparation, instructor authoring, first-person exploration, and a short equipment activity.

The existing literature review identifies a patient monitor, an infusion pump, an adjustable bed, and a nurse-call unit as relevant pilot examples. Their final selection and the actions taught must be agreed with appropriate domain input. They should not be treated as a confirmed inventory of functioning devices in the reviewed desktop build.

A representative target experience is:

1. An instructor supplies an approved capture or ready-made model and reviews the prepared environment.
2. The instructor defines relevant areas, equipment information, and a short activity with an observable outcome.
3. A learner enters the environment from a first-person perspective, moves through the prepared accessible area, locates the selected equipment, and consults contextual information.
4. The learner performs the supported simulated actions and receives the feedback defined for the activity.
5. The instructor reviews the activity outcome and can reopen the authored content for correction or reuse.

The proposed minimum end-to-end demonstration is a captured environment carried through preparation into the editor, at least one separately interactive equipment item, an instructor-authored activity, and a learner attempt. Ready-made models remain a supported alternative and a useful development baseline, but they do not by themselves demonstrate the photo/video generation objective.

The pilot concerns introductory recognition and simulated interaction. It does not establish clinical competence, authorize independent operation of real medical equipment, or replace supervised clinical training.

## 8. Research and Technical Feasibility

The team's LingBot-Map, COLMAP, and Gaussian Splatting work provides experimental evidence for parts of environment generation. It is separate from the implemented training application.

Local LingBot inference and export were exercised on bounded video-frame sets. The comparison work examined how LingBot- and COLMAP-derived cameras affected Gaussian rendering under a common local training setup. Within the matched experiments, the COLMAP-camera runs produced stronger image-comparison scores. Further sampling and matching experiments improved the size of the largest connected camera model, while leaving gaps and unregistered views. These observations support continued investigation, rather than a general ranking of reconstruction methods. [Experiment ledger](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/a2041ebca55b1577b54974bff3499b114f4c37d7/research/monocular-3d-reconstruction/technical/EXPERIMENTS.md).

The limitations materially affect product feasibility:

- The experiments did not establish physical scale or camera accuracy against independent ground truth.
- Camera estimation may have used images later reserved for rendering evaluation; this limits the independence of those comparisons.
- Point clouds and Gaussian representations are not automatically editable meshes, collision surfaces, navigation geometry, or separately interactive equipment.
- The research did not validate GLB conversion, an integrated Unity training workflow, stereo rendering, or real-headset performance.
- Memory use, capture quality, missing surfaces, and manual preparation effort remain practical constraints. The shared research archive also omits private inputs and the complete local experiment environment.

The product should therefore accept reviewed environment outputs through a documented preparation boundary rather than depend on a named reconstruction model. A hybrid approach—reconstructed static surroundings with separately prepared equipment—is a candidate to evaluate, not a finalized implementation decision.

Detailed methods, measurements, and limitations remain in the [research branch](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/tree/research/monocular-3d-reconstruction), [methods record](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/a2041ebca55b1577b54974bff3499b114f4c37d7/research/monocular-3d-reconstruction/technical/METHODS.md), and [limitations record](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/a2041ebca55b1577b54974bff3499b114f4c37d7/research/monocular-3d-reconstruction/technical/LIMITATIONS_AND_NEXT.md).

**Source consistency note.** The existing [Literature and Technology Review](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/wiki/Literature-and-Technology-Review) describes basic interactions for four nursing devices. That complete device implementation could not be substantiated in the examined desktop source baseline. This document retains those devices as pilot candidates and does not classify them as verified current capabilities. The appropriate next step is to identify and validate the corresponding implementation version before changing that classification.

## 9. Scope Limitations

The product vision does not imply automatic conversion of arbitrary media into a complete training simulation. Capture coverage, reflective or texture-poor surfaces, scale, geometry preparation, equipment separation, and content review can require manual work. Natural navigation is limited to reviewed regions and cannot be inferred from visual reconstruction quality.

The graduation scope does not require a new reconstruction foundation model, unrestricted automatic generation of equipment behavior, clinical certification, or support for every workplace and headset. Features such as online processing and common desktop/VR content are development targets, not claims of current availability or universal compatibility.

Captured media and third-party assets require permission appropriate to their use and distribution. Choosing a local runtime does not by itself establish privacy, security certification, or operation without network access. Those properties require explicit processing boundaries and verification.

No unagreed performance, capacity, completion date, or educational-effectiveness threshold is established by this document. The later requirements and test plans should define concrete acceptance conditions using the selected assets, equipment activity, users, and test hardware.

## 10. Success Criteria

The following criteria describe the evidence expected for the target scope. They are not a report that the corresponding tests have already passed.

- **SC1 — Environment creation and preparation (O1, O6):** an approved photo/video capture is processed, its result is reviewed, and the preparation steps needed to make it usable in the editor are documented. The ready-made-model route is demonstrated separately.
- **SC2 — Instructor authoring and persistence (O2, O6):** an instructor can organize areas, associate selected equipment with information and an activity, preview the content, and save and reopen it without losing the reviewed relationships or explanations.
- **SC3 — First-person accessibility (O3):** a learner can complete an agreed route through regions that are physically accessible in the reference workplace. Scale, floor support, collision behavior, and any inaccessible or excluded regions are checked and recorded for the prepared environment.
- **SC4 — Guided equipment activity (O4):** the selected equipment responds to defined simulated actions, and the activity distinguishes the agreed correct and incorrect attempts with appropriate feedback and a reviewable outcome.
- **SC5 — Desktop and VR consistency (O5):** the selected activity uses common educational content across desktop and a chosen, tested headset configuration. Input, readability, navigation comfort, and performance are evaluated in their actual delivery environments.
- **SC6 — Processing and failure transparency (O1, O6):** the chosen local and online processing paths make data movement explicit and provide understandable behavior for unavailable resources, failed reconstruction, cancellation, and unusable results.

Evaluation should consider authoring effort and learner task performance, including errors and assistance required. Participant recruitment, domain approval, instruments, hardware budgets, and numerical thresholds remain to be agreed before evaluation. A small technical or usability pilot should be reported at that scale and should not be generalized into demonstrated clinical effectiveness.

This baseline should be carried into subsequent documents through the objective and success-criterion identifiers. Any later change to scope or capability status should identify its evidence and be reviewed explicitly.
