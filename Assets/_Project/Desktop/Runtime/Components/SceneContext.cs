using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // What a component or pack sees of the open scene. The session fills Catalogue, Rules and ActivePacks.
    public sealed class SceneContext
    {
        public LoadedScene Scene;
        public TrainingProject Project;
        public DesktopNavigation Navigation;
        public VisualElement Root;
        public Light KeyLight;
        public StepCatalogue Catalogue;
        public IStepRules Rules;
        public IReadOnlyList<IContentPack> ActivePacks;
        public event Action Changed;
        readonly List<IDisposable> owned = new List<IDisposable>();

        public void RaiseChanged() => Changed?.Invoke();
        // A pack's Build hands over what it created; the session disposes it with the scene.
        public void Own(IDisposable item) { if (item != null) owned.Add(item); }
        internal void DisposeOwned()
        {
            for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
            owned.Clear();
        }
    }
}
