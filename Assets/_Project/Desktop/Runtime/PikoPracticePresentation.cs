using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    public sealed partial class PikoPortrait
    {
        enum PracticeEntrance { Spin, Somersault, Roll, DoubleHop, Glide, Count }

        const float ArrivalSeconds = .78f, RoomModelHeight = .85f;
        readonly System.Random practiceRandom = new System.Random();
        float? practiceArrivalTime;
        float portraitHeight;
        PracticeEntrance previousEntrance = PracticeEntrance.Count;
        Transform practiceAnchor;
        GameObject practiceModel;
        Animation practiceAnimation;

        internal void SetPracticeAnchor(Transform anchor)
        {
            if (practiceAnchor == anchor) return;
            if (practiceModel != null) Destroy(practiceModel);
            practiceAnchor = anchor;
            practiceModel = null;
            practiceAnimation = null;
        }

        void ShowPracticeModel(bool show)
        {
            if (show && practiceAnchor != null && practiceModel == null && portraitCamera != null)
            {
                // The portrait already owns the imported meshes and clips. Reuse them under the room root.
                practiceModel = Instantiate(modelRoot, practiceAnchor, false);
                practiceModel.name = "Piko training model";
                foreach (var child in practiceModel.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = practiceAnchor.gameObject.layer;
                practiceAnimation = practiceModel.GetComponentInChildren<Animation>();
            }
            if (practiceModel != null)
            {
                practiceModel.SetActive(show);
                if (show && !practiceAnimation.IsPlaying("Idle"))
                {
                    practiceAnimation["Idle"].wrapMode = WrapMode.Loop;
                    practiceAnimation.Play("Idle");
                }
            }
            practicePortrait.style.display = practicePortrait.image != null && !(show && practiceModel != null)
                ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void BeginPracticeEntrance()
        {
            int variantCount = (int)PracticeEntrance.Count;
            int prior = (int)previousEntrance;
            int next = practiceRandom.Next(prior < variantCount ? variantCount - 1 : variantCount);
            previousEntrance = (PracticeEntrance)(next >= prior ? next + 1 : next);
            practiceArrivalTime = Time.unscaledTime;
            if (practiceModel != null && practiceModel.activeSelf)
                ApplyPracticePose(Quaternion.identity, 0, 0, .8f, 0);
            else Idle();
        }

        void ClearPracticePresentation()
        {
            practiceArrivalTime = null;
            if (modelRoot != null && portraitCamera != null) ApplyPracticePose(Quaternion.identity, 0, 0, 1);
        }

        void LateUpdate()
        {
            if (waving && animationPlayer != null && !animationPlayer.IsPlaying("Wave")) Idle();
            if (portraitCamera == null || practiceArrivalTime is not float arrival) return;

            float time = Mathf.Clamp01((Time.unscaledTime - arrival) / ArrivalSeconds);
            if (time >= 1)
            {
                practiceArrivalTime = null;
                ApplyPracticePose(Quaternion.identity, 0, 0, 1);
                return;
            }

            float turn = Mathf.SmoothStep(0, 360, time);
            float arc = Mathf.Sin(Mathf.PI * time);
            switch (previousEntrance)
            {
                case PracticeEntrance.Somersault:
                    ApplyPracticePose(Quaternion.AngleAxis(-turn, Vector3.right), 0, .065f * arc, 1 - .19f * arc, time);
                    break;
                case PracticeEntrance.Roll:
                    ApplyPracticePose(Quaternion.AngleAxis(turn, Vector3.forward), .075f * Mathf.Sin(2 * Mathf.PI * time), 0, 1 - .22f * arc, time);
                    break;
                case PracticeEntrance.DoubleHop:
                    ApplyPracticePose(Quaternion.Euler(0, 0, 13 * Mathf.Sin(2 * Mathf.PI * time)),
                        0, .11f * Mathf.Abs(Mathf.Sin(2 * Mathf.PI * time)), 1 - .14f * arc, time);
                    break;
                case PracticeEntrance.Glide:
                    ApplyPracticePose(Quaternion.Euler(0, 40 * (1 - time), -25 * arc),
                        -.13f * (1 - time), .065f * arc, .80f + .20f * time, time);
                    break;
                default:
                    ApplyPracticePose(Quaternion.AngleAxis(turn, Vector3.up), 0, 0, 1, time);
                    break;
            }
        }

        void ApplyPracticePose(Quaternion rotation, float sideways, float height, float scale, float progress = 1)
        {
            if (practiceModel != null && practiceModel.activeSelf)
            {
                float roomScale = RoomModelHeight * scale / portraitHeight;
                // Piko faces the entry view, so its left is toward the room's right wall.
                var entryOffset = Vector3.left * (.38f * (1 - Mathf.SmoothStep(0, 1, progress)));
                var offsetInRoom = entryOffset + RoomModelHeight * new Vector3(sideways, height, 0);
                var centre = portraitCenter - portraitRestPosition;
                practiceModel.transform.localScale = Vector3.one * roomScale;
                practiceModel.transform.SetLocalPositionAndRotation(offsetInRoom - rotation * (centre * roomScale), rotation);
                return;
            }
            var axes = portraitCamera.transform;
            var offset = portraitHeight * (axes.right * sideways + axes.up * height);
            modelRoot.transform.localScale = Vector3.one * scale;
            modelRoot.transform.SetPositionAndRotation(portraitCenter + offset + rotation * ((portraitRestPosition - portraitCenter) * scale), rotation);
        }
    }
}
