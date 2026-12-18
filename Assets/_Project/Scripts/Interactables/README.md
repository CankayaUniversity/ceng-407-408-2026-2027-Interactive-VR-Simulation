# Simulation.Interactables

## Overview
Concrete `IInteractable` objects of the training-lab scene (namespace `Simulation.Interactables`,
default runtime assembly): a test emergency button and the two-stage operating-room device hotspots.
Stage 1 (`MedicalDeviceHotspot`) shows what a device does and reveals a floating orb; stage 2
(`DeviceHowItWorksOrb`) shows how it works. Each interaction is reported to the web host through
[WebBridge](../WebBridge/README.md) and shown in [UI](../UI/README.md).

## Interface
- `TestEmergencyButton : MonoBehaviour, IInteractable` (`buttonId`, default `emergency_btn_01`; serialized `webBridge`) (`TestEmergencyButton.cs`).
- `MedicalDeviceHotspot : MonoBehaviour, IInteractable` (`deviceNumber`, `deviceNameEnglish`, `whatItDoesEnglish`, `howItWorksEnglish`, `howItWorksOrb`; `InteractionID = device_<n>_what_it_does`), requires a `Collider` (`MedicalDeviceHotspot.cs`).
- `DeviceHowItWorksOrb : MonoBehaviour, IInteractable` (`deviceNumber`, `deviceNameEnglish`, `howItWorksEnglish`, `IsCompleted`; `InteractionID = device_<n>_how_it_works`), requires a `Collider` (`DeviceHowItWorksOrb.cs`).
- Contracts used: `IInteractable`, `InteractorContext` from [Interaction](../Interaction/README.md).

## Invariants
- `MedicalDeviceHotspot.Awake` copies its device number, name and how-it-works text into the linked orb and hides the orb until the hotspot is used (`MedicalDeviceHotspot.cs:51-58`, `:121-124`).
- Step ids sent to the web host are `device_<n>_what_it_does`, `device_<n>_how_it_works` and the button's `buttonId` (`MedicalDeviceHotspot.cs:127`, `DeviceHowItWorksOrb.cs:97`, `TestEmergencyButton.cs:52`). They are inserted into JSON without escaping, so they must not contain quotes.
- `TestEmergencyButton` can be pressed once (`CanInteract` returns `!isPressed`) (`TestEmergencyButton.cs:29-32`).
- Hotspot and orb create a per-renderer material instance and destroy it in `OnDestroy` (`MedicalDeviceHotspot.cs:47`, `:152-157`; `DeviceHowItWorksOrb.cs:43`, `:122-127`). `TestEmergencyButton` uses `meshRenderer.material` without destroying it (`TestEmergencyButton.cs:25`).

## Side Effects
- File-system writes: none.
- Web host messages: `WebBridgeService.ReportStepCompletedStatic(...)` on each device interaction (`MedicalDeviceHotspot.cs:127`, `DeviceHowItWorksOrb.cs:97`) and `webBridge.ReportStepCompleted(...)` on the button (`TestEmergencyButton.cs:52`); in WebGL players these call JavaScript, elsewhere they only log.
- UI: `MedicalDeviceUIController.Instance.ShowInfo(...)` (`MedicalDeviceHotspot.cs:110-118`, `DeviceHowItWorksOrb.cs:87-95`).
- Scene state: colour changes on material instances, orb activation, orb float animation every `Update` (`DeviceHowItWorksOrb.cs:54-59`), label billboarding every `LateUpdate` (`MedicalDeviceHotspot.cs:71-81`).
- Logging: `Debug.Log` (`TestEmergencyButton.cs:48`, `MedicalDeviceHotspot.cs:128`, `DeviceHowItWorksOrb.cs:98`).
- No network (other than the WebGL host bridge), process, registry or PlayerPrefs access.

## Verification
- Run: `powershell -File desktop-tools/Test-Unity.ps1` (Unity EditMode tests; the default filter `WorkplaceStudio.Tests` has no tests for this folder)
