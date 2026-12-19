using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Connects the TrainingEditor component to DesktopBootstrap: toolbar toggle, Gemini client and host callbacks.
    public sealed partial class DesktopBootstrap : ITrainingEditorHost
    {
        TrainingEditor trainingEditor;
        GeminiClient trainingGemini;
        // The HUD tour answers drafts from a canned reply; the real Gemini API is never called from tests or the tour.
        internal Func<string, CancellationToken, Task<string>> TrainingGenerateOverride;

        internal TrainingEditor Editor => trainingEditor;
        GeminiClient TrainingGemini => trainingGemini ?? (trainingGemini = new GeminiClient(() => PikoAiConfig.Load(), () => TrainingLanguage, text => Message(text)));

        VisualElement ITrainingEditorHost.Host => workspaceBody;
        void ITrainingEditorHost.Message(string text) => Message(text);
        void ITrainingEditorHost.Confirm(string title, string text, Action accepted) => Confirm(title, text, accepted);
        void ITrainingEditorHost.Changed() => Changed();
        PikoLanguage ITrainingEditorHost.Language => TrainingLanguage;
        void ITrainingEditorHost.DropDown(GenericDropdownMenu menu, VisualElement anchor) => DropDown(menu, anchor);

        TrainingEditor NewTrainingEditor()
        {
            var editor = new TrainingEditor(this, itemPicker,
                (json, token) => TrainingGenerateOverride != null ? TrainingGenerateOverride(json, token) : TrainingGemini.Generate(json, token),
                () => TrainingGenerateOverride != null || HasGeminiKey());
            editor.Toggled += UpdateTrainingButtonState;
            return editor;
        }

        static bool HasGeminiKey() => !string.IsNullOrWhiteSpace(PikoAiConfig.Load().apiKey);

        void ToggleTrainingEditor()
        {
            if (trainingEditor == null || project == null || busy || !editing || equipmentPractice != null) return;
            if (trainingEditor.IsOpen) trainingEditor.Close();
            else { itemPicker?.Close(); trainingEditor.Open(workspaceBody); }
            UpdateTrainingButtonState();
        }

        void UpdateTrainingButtonState() => trainingButton?.EnableInClassList("selected", trainingEditor?.IsOpen == true);
    }
}
