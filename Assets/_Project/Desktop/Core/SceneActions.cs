using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // What Studio knows about the scene engine right now.
    public sealed class EngineState
    {
        public bool Found, Checked, AtelierReady, JobRunning;
        public bool VideoTools;             // COLMAP and Brush are installed, known after the check
        public bool ClaudeReady;            // Claude Code is signed in, known after the check
        public string Root;                 // the engine folder, when found
        public string AiDirector;           // the engine's AI director model, or null when it is off (after the check)

        // Settings' status line.
        public string Describe()
        {
            if (!Found) return "Engine not found";
            if (!Checked) return "Engine found · checking…";
            if (!AtelierReady) return "Engine found · Atelier off: run claude, then /login";
            return "Engine found · Atelier ready · AI director " + (string.IsNullOrEmpty(AiDirector) ? "off" : AiDirector);
        }
    }

    public enum SceneAction { Open, WatchBuild, Revise, EditPoints, Rebuild, Rename, Delete }

    public sealed class ActionState
    {
        public SceneAction Action;
        public bool Visible, Enabled;
        public string Reason;   // why a visible action is off
    }

    // Which actions a scene offers in the strip and the library, and why one is off.
    public static class SceneActions
    {
        public const string NeedsEngine = "Needs the scene engine on this computer";
        public const string CheckingEngine = "Checking the scene engine…";
        public const string JobRunning = "Another scene is being built.";

        public static IReadOnlyList<ActionState> For(SceneEntry entry, EngineState engine)
        {
            engine = engine ?? new EngineState();
            return ((SceneAction[])Enum.GetValues(typeof(SceneAction))).Select(action => State(entry, engine, action)).ToList();
        }

        static ActionState State(SceneEntry entry, EngineState engine, SceneAction action)
        {
            var state = new ActionState { Action = action };
            if (entry.Problem != null)
            {
                state.Visible = state.Enabled = action == SceneAction.Open || (action == SceneAction.Delete && entry.IsUserScene);
                return state;
            }
            switch (action)
            {
                case SceneAction.Open:
                case SceneAction.EditPoints:
                    state.Visible = state.Enabled = true;
                    break;
                case SceneAction.WatchBuild:
                    state.Visible = state.Enabled = entry.Kind != SceneKind.Captured;
                    break;
                case SceneAction.Rename:
                case SceneAction.Delete:
                    state.Visible = state.Enabled = entry.IsUserScene;
                    break;
                case SceneAction.Revise:
                    state.Visible = entry.IsUserScene && entry.SourcePhoto != null && (entry.Kind == SceneKind.Atelier || entry.Kind == SceneKind.Fast);
                    Gate(state, engine, needsAtelier: true);
                    break;
                case SceneAction.Rebuild:
                    state.Visible = entry.Kind != SceneKind.Captured && entry.SourcePhoto != null && engine.Found;
                    Gate(state, engine, needsAtelier: entry.Kind == SceneKind.Atelier);
                    break;
            }
            if (!state.Visible) state.Enabled = false;
            return state;
        }

        static void Gate(ActionState state, EngineState engine, bool needsAtelier)
        {
            state.Enabled = engine.Found && engine.Checked && (!needsAtelier || engine.AtelierReady) && !engine.JobRunning;
            if (!state.Visible || state.Enabled) return;
            if (!engine.Found || (needsAtelier && engine.Checked && !engine.AtelierReady)) state.Reason = NeedsEngine;
            else if (!engine.Checked) state.Reason = CheckingEngine;
            else state.Reason = JobRunning;
        }
    }
}
