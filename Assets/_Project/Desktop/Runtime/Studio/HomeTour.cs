using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // The home screen's tour (spec "Nokta turu"). For each of the scene's first six points, in document order, the
    // camera glides to the point (2.6 s), the point's card shows, stays 5.2 s and hides, and the camera glides back to
    // the overview (2.6 s) before the next point; after the last one it starts over. Points land right of the middle
    // (x 72%, y 46%), clear of the title and the buttons. Pointing at the scene or at the card pauses it: a glide under way still
    // ends, and the card stays open. A scene without points turns slowly around its home view instead (±3°, a 40 s sine).
    // With the tour off in Settings or reduce motion on, the camera stays at the overview and no card shows.
    public sealed class HomeTour
    {
        public const int MaxPoints = 6;
        public const float PointX = .72f, PointY = .46f;
        const float TurnDegrees = 3, TurnSeconds = 40;
        // How long a card waits for the blurred picture of the scene before it shows on the plain fill.
        const float PictureWait = .3f;

        enum Step { Waiting, ToPoint, Arriving, Holding, ToOverview, AtOverview, Turning, Still }

        readonly IStudioHost host;
        readonly PointCard card;
        readonly Func<bool> clear;
        readonly Func<Pose> home;
        readonly Func<Vector3?> pivot;
        readonly Action<Pose, bool> moving;
        readonly IVisualElementScheduledItem tick;
        readonly List<Hotspot> points = new List<Hotspot>();
        TrainingProject project;
        Step step;
        // `token` changes whenever the tour stops or its scene changes, so the callbacks of older glides and pictures
        // do nothing.
        int index, token;
        float held, turned, last, arrivedAt;
        bool gliding, scenePointed;

        public bool Running { get; private set; }
        public bool Paused => scenePointed || card.Hovered;
        // The card of the current point is on screen (the HUD tour waits for it).
        public bool CardShown => Running && step == Step.Holding && card.Shown;

        // `clear` says when the scene may be toured: the home screen is visible and its fog has gone. `home` is the view
        // between two points (the overview without it). `moving` hears each glide: its end, then true on arrival. A scene without
        // points turns around `pivot` (what the view looks at without it), which so keeps its place on the screen.
        public HomeTour(IStudioHost host, PointCard card, Func<bool> clear = null, Func<Pose> home = null, Action<Pose, bool> moving = null, Func<Vector3?> pivot = null)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            this.card = card ?? throw new ArgumentNullException(nameof(card));
            this.clear = clear ?? (() => true);
            this.home = home ?? (() => project?.overview);
            this.moving = moving;
            this.pivot = pivot ?? (() => null);
            card.AskPiko += Ask;
            tick = host.Root.schedule.Execute(Tick).Every(0);
            tick.Pause();
        }

        bool Enabled => host.Settings == null || (host.Settings.tourHome && !host.Settings.reduceMotion);

        // Starts, or goes on from the point it stopped at; it waits until the scene is loaded and clear.
        public void Start()
        {
            if (Running) return;
            Running = true; token++;
            step = Step.Waiting; last = Time.unscaledTime;
            tick.Resume();
        }

        // Stops where it is (leaving the home screen, opening a window or a scene); the next start goes on with the
        // point after the one whose card was showing.
        public void Stop()
        {
            if (!Running) return;
            Running = false; token++;
            tick.Pause();
            card.Hide();
            if (gliding) { gliding = false; host.Navigation.CancelMove(); }
            if ((step == Step.Arriving || step == Step.Holding) && points.Count > 0) index = (index + 1) % points.Count;
            if (step != Step.Turning && step != Step.Still) step = Step.Waiting;
        }

        // The pointer is over the scene (the home screen's hit area).
        public void Pause(bool paused) => scenePointed = paused;

        void Tick()
        {
            float now = Time.unscaledTime, delta = Mathf.Clamp(now - last, 0, .1f);
            last = now;
            var current = host.BackdropProject;
            if (current != project) Restart(current);
            if (project == null || !clear()) return;
            switch (step)
            {
                case Step.Waiting:
                case Step.AtOverview:
                    if (!Enabled) Settle();
                    else if (points.Count == 0) { step = Step.Turning; Turn(); }
                    else if (!Paused) GlideToPoint();
                    break;
                case Step.Arriving:
                    if (now - arrivedAt >= PictureWait) ShowCard(null);
                    break;
                case Step.Holding:
                    card.Track(ScreenPoint(points[index]));
                    if (!Paused) held += delta;
                    if (held < StudioTheme.PointHoldSeconds) break;
                    card.Hide();
                    index = (index + 1) % points.Count;
                    GlideToOverview();
                    break;
                case Step.Turning:
                    if (!Enabled) { Settle(); break; }
                    if (!Paused) turned += delta;
                    Turn();
                    break;
            }
        }

        // A new scene behind the home screen: its first points, from the first one.
        void Restart(TrainingProject current)
        {
            token++; gliding = false;
            card.Hide();
            project = current; points.Clear(); index = 0; turned = 0; step = Step.Waiting;
            if (current?.editor?.hotspots != null) points.AddRange(current.editor.hotspots.Where(spot => spot != null).Take(MaxPoints));
        }

        void Settle()
        {
            step = Step.Still;
            if (home() != null) host.Navigation.Apply(home());
        }

        void Turn()
        {
            var overview = home();
            if (overview == null) return;
            float degrees = TurnDegrees * Mathf.Sin(2 * Mathf.PI * turned / TurnSeconds);
            var eye = Coordinates.ToUnity(overview.position); var target = Coordinates.ToUnity(overview.target);
            var turn = Quaternion.AngleAxis(degrees, Vector3.up); var centre = pivot() ?? target;
            host.Navigation.Apply(new Pose
            {
                position = Coordinates.ToSource(centre + turn * (eye - centre)), target = Coordinates.ToSource(centre + turn * (target - centre)), fovDegrees = overview.fovDegrees
            });
        }

        void GlideToPoint()
        {
            step = Step.ToPoint;
            var spot = points[index];
            Glide(() => PointPose(spot), Arrive);
        }

        void GlideToOverview()
        {
            step = Step.ToOverview;
            if (home() == null) { step = Step.AtOverview; return; }
            Glide(home, () => step = Step.AtOverview);
        }

        // A glide that is cancelled (Esc, say) while the tour runs starts again; one from an older tour does nothing.
        void Glide(Func<Pose> pose, Action arrived)
        {
            int mine = token;
            gliding = true;
            var end = pose();
            moving?.Invoke(end, false);
            host.Glide(end, StudioTheme.CameraSeconds, result =>
            {
                if (mine != token || !Running) return;
                gliding = false;
                if (result == DesktopMoveResult.Completed) moving?.Invoke(end, true);
                if (result == DesktopMoveResult.Completed) arrived();
                else Glide(pose, arrived);
            });
        }

        // The pose ActivateHotspot uses (from the point's area camera toward it), turned so the point lands at
        // (72%, 46%) of the view.
        Pose PointPose(Hotspot spot)
        {
            var area = project.editor?.zones?.Find(zone => zone.id == spot.zoneId);
            var close = CloseUpPose.For(Coordinates.ToSource(host.PointWorldPosition(spot)), area?.camera, project.overview);
            var view = host.Navigation.View;
            float aspect = view != null && view.aspect > 0 ? view.aspect : 16f / 9;
            return CloseUpPose.Framed(close, PointX, PointY, aspect);
        }

        // At the point: the screen is taken for the card's glass, then the card shows (on the plain fill when the
        // picture does not come in time).
        void Arrive()
        {
            step = Step.Arriving; arrivedAt = Time.unscaledTime;
            int mine = token, at = index;
            SceneSnapshot.CaptureBlurred(host.Navigation, picture =>
            {
                if (mine != token || step != Step.Arriving || at != index) { SceneSnapshot.Release(picture); return; }
                ShowCard(picture);
            });
        }

        void ShowCard(Texture picture)
        {
            var spot = points[index];
            card.Show(spot, index, project.editor.hotspots.Count, ScreenPoint(spot), picture);
            step = Step.Holding; held = 0;
        }

        // Where a point is on the home screen, in UI pixels; a point behind the camera stays where the tour puts points.
        Vector2 ScreenPoint(Hotspot spot)
        {
            var area = card.Area;
            var view = host.Navigation.View;
            var viewport = view != null ? view.WorldToViewportPoint(host.PointWorldPosition(spot)) : new Vector3(PointX, 1 - PointY, 1);
            if (viewport.z <= 0) viewport = new Vector3(PointX, 1 - PointY, 1);
            return new Vector2(viewport.x * area.x, (1 - viewport.y) * area.y);
        }

        void Ask()
        {
            if (!Running || step != Step.Holding || project == null || host.Backdrop == null) return;
            host.AskPiko(host.Backdrop, points[index]);
        }
    }
}
