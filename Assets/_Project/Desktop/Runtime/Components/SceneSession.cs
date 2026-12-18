using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Lives as long as one loaded scene. Catalogue and rules come from every pack, so any scene can hold any
    // pack's steps; Build and DefaultTraining come only from packs that apply to this scene.
    public sealed class SceneSession : IDisposable
    {
        readonly SceneContext context;
        readonly List<ISceneComponent> attached = new List<ISceneComponent>();
        bool disposed;

        SceneSession(SceneContext context) { this.context = context; }

        public SceneContext Context => context;

        public static SceneSession Open(SceneContext context, IEnumerable<ISceneComponent> components)
        {
            var session = new SceneSession(context);
            var catalogue = new StepCatalogue();
            foreach (var pack in ContentPacks.All) catalogue.Add(pack.Actions);
            context.Catalogue = catalogue;
            // Rules are stateful per run, so every session takes fresh instances.
            context.Rules = new CompositeRules(ContentPacks.All.Select(pack => pack.Rules));
            context.ActivePacks = ContentPacks.All.Where(pack => pack.AppliesTo(context.Scene)).ToList();
            foreach (var pack in context.ActivePacks)
            {
                // An unusual scene must not stop from opening: it is a plain model without that pack's extras.
                try { pack.Build(context); }
                catch (Exception error) { Debug.LogException(error); }
            }
            foreach (var component in components ?? Enumerable.Empty<ISceneComponent>())
            {
                component.Attach(context);
                session.attached.Add(component);
            }
            return session;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = attached.Count - 1; i >= 0; i--) attached[i].Detach();
            attached.Clear();
            context.DisposeOwned();
        }
    }
}
