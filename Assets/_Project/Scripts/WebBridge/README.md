# Simulation.WebBridge

## Overview
Bridge between the WebGL training-lab player and its host web page (namespace `Simulation.WebBridge`,
default runtime assembly). In a WebGL player it calls JavaScript functions declared with
`[DllImport("__Internal")]` (implemented in `Assets/Plugins/WebGL/WebBridge.jslib`, outside this folder);
in the Editor and other platforms it only logs the JSON it would send.

## Interface
- `WebBridgeService : MonoBehaviour`: static `Instance`; `ReportStepCompleted(stepId, isSuccess, timeSpent)`, static `ReportStepCompletedStatic(...)`, `ReportSimulationFinished(totalScore, mistakeCount, totalDuration)` (`WebBridgeService.cs:17-64`).
- Called from JavaScript through `unityInstance.SendMessage("WebBridgeReceiver", ...)`: `InitializeSimulationFromWeb(string jsonConfig)`, `SetWebGLKeyboardCapture(int capture)` (`WebBridgeService.cs:66-78`).
- JavaScript imports: `NotifyWebUnityReady()`, `SendStepProgressToWeb(string)`, `SendSimulationResultToWeb(string)` (`WebBridgeService.cs:8-15`).

## Invariants
- The GameObject must be named `WebBridgeReceiver` for the page's `SendMessage` calls to arrive (`WebBridgeService.cs:66`, `:72`).
- The first `WebBridgeService` to wake becomes `Instance`; later ones are not destroyed (`WebBridgeService.cs:19-22`).
- Payloads: `{"stepId","isSuccess","timeSpent"}` and `{"totalScore","mistakeCount","totalDuration"}` built by string interpolation (`WebBridgeService.cs:41`, `:48`, `:58`). `stepId` is not escaped, and `{timeSpent:F2}` / `{totalDuration:F2}` use the current culture, so a culture with a decimal comma (for example `tr-TR`) produces invalid JSON.
- `InitializeSimulationFromWeb` only logs its input; nothing is parsed yet (`WebBridgeService.cs:67-70`).

## Side Effects
- File-system writes: none.
- Browser host calls (WebGL player only): `NotifyWebUnityReady` in `Start` (`WebBridgeService.cs:27`), `SendStepProgressToWeb` (`:50`), `SendSimulationResultToWeb` (`:61`).
- Global state: `WebGLInput.captureAllKeyboardInput` (`WebBridgeService.cs:76-77`).
- Logging in non-WebGL builds and the Editor: `Debug.Log` (`WebBridgeService.cs:29`, `:42`, `:53`, `:63`, `:69`).
- No HTTP, process, registry or PlayerPrefs access.

## Verification
- Run: `powershell -File desktop-tools/Test-Unity.ps1` (Unity EditMode tests; the default filter `WorkplaceStudio.Tests` has no tests for this folder)
