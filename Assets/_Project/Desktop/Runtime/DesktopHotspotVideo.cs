using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UIElements;
using UnityEngine.Video;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public sealed partial class DesktopBootstrap
    {
        string pendingVideos;
        Hotspot videoHotspot;
        VisualElement videoPreview, videoSurface, videoOverlay, largeVideoSurface;
        Image inlineVideoImage, largeVideoImage;
        Label inlineVideoStatus, largeVideoStatus;
        Button videoPlayPause, videoRewind, videoForward;
        Slider videoTimeline;
        Label videoTime;
        VideoPlayer localVideo;
        YoutubeVideoHost youtubeVideo;
        string videoStatus;
        float youtubeDeadline;
        bool videoFailed, videoWasVisible, videoWasExpanded;
        bool videoPaused, videoEnded, videoPlayRequested, draggingTimeline;
        double? queuedVideoSeek, activeVideoSeek;
        // YouTube's picture of a video, by its id, for the still on the scene's card.
        static readonly Dictionary<string, Texture2D> youtubeStills = new Dictionary<string, Texture2D>();

        Func<HotspotVideo> AddHotspotVideoFields(HotspotVideo initial, Action<string> showError)
        {
            HotspotVideo file = initial?.LocalFile != null ? initial : null;
            var source = new DropdownField("Video source", new List<string> { "No video", "Computer file", "YouTube link" },
                file != null ? 1 : initial?.youtubeId != null ? 2 : 0);
            var local = Box("hotspot-video");
            var fileName = Label(file?.name ?? "No video file selected.", "muted");
            local.Add(fileName);
            local.Add(Button("Choose video file…", () =>
            {
                navigation.ReleasePointer();
                showError(null);
                try
                {
                    var path = WindowsFileDialog.OpenVideo();
                    if (path == null) return;
                    pendingVideos ??= Path.Combine(Path.GetTempPath(), "WorkplaceStudio-video-" + Guid.NewGuid().ToString("N"));
                    file = HotspotVideo.StageLocal(path, pendingVideos);
                    fileName.text = file.name;
                }
                catch (Exception error) { showError("Could not attach video: " + error.Message); }
            }));
            var link = new TextField("YouTube URL") { maxLength = 2048, value = initial?.youtubeId == null ? "" : YoutubeLink(initial.youtubeId) };
            void UpdateFields()
            {
                local.style.display = source.index == 1 ? DisplayStyle.Flex : DisplayStyle.None;
                link.style.display = source.index == 2 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            source.RegisterValueChangedCallback(_ => { UpdateFields(); showError(null); });
            link.RegisterValueChangedCallback(_ => showError(null));
            inspector.Add(source); inspector.Add(local); inspector.Add(link); UpdateFields();
            return () =>
            {
                if (source.index == 2) return HotspotVideo.FromYoutube(link.value);
                if (source.index == 1) return file ?? throw new InvalidDataException("Choose a video file before saving the information point.");
                return null;
            };
        }

        static string YoutubeLink(string id) => "https://www.youtube.com/watch?v=" + id;

        void AddHotspotVideoPreview(Hotspot spot)
        {
            if (spot.video == null) return;
            if (videoPreview != null) { details.Add(videoPreview); return; }

            videoHotspot = spot;
            videoPreview = Box("hotspot-video");
            bool youtube = spot.video.youtubeId != null;
            // On the scene's card a YouTube video is a still picture until it is enlarged: YouTube draws in its own
            // window over the whole interface and cannot follow a card that moves.
            bool still = youtube && PreviewLayout;
            VisualElement square;
            if (still) { inlineVideoImage = null; square = CreateYoutubeStill(spot.video.youtubeId, out inlineVideoStatus); }
            else square = CreateVideoSurface(out inlineVideoImage, out inlineVideoStatus);
            videoSurface = square;
            square.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                if (Mathf.Abs(evt.newRect.width - evt.newRect.height) > .5f)
                    square.style.height = evt.newRect.width;
            });
            if (!youtube || still) videoSurface.RegisterCallback<ClickEvent>(_ => ExpandHotspotVideo());
            videoPreview.Add(videoSurface);
            videoPreview.Add(Button("Enlarge video", ExpandHotspotVideo));
            if (youtube) videoPreview.Add(Button("Open on YouTube", () => Application.OpenURL(YoutubeLink(spot.video.youtubeId))));
            details.Add(videoPreview);
            SetVideoStatus("Loading video…");
        }

        VisualElement CreateVideoSurface(out Image image, out Label feedback)
        {
            var element = Box("hotspot-video-surface");
            image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("hotspot-video-image");
            feedback = Label("", "hotspot-video-status"); feedback.pickingMode = PickingMode.Ignore;
            element.Add(image); element.Add(feedback);
            return element;
        }

        // YouTube's picture of the video (fetched once, then kept) under a ▶; a dark square with the ▶ until it comes,
        // or if it cannot be fetched. The still shows no status: loading and failures show in the large view, so the
        // status label it hands back is never added.
        VisualElement CreateYoutubeStill(string id, out Label feedback)
        {
            var element = Box("hotspot-video-surface");
            element.AddToClassList("hotspot-video-still");
            var image = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            image.AddToClassList("hotspot-video-image");
            element.Add(image);
            var play = Label("▶", "hotspot-video-play"); play.pickingMode = PickingMode.Ignore; element.Add(play);
            feedback = Label("", "hotspot-video-status");
            if (youtubeStills.TryGetValue(id, out var known) && known != null) { image.image = known; return element; }
            var request = UnityWebRequestTexture.GetTexture("https://i.ytimg.com/vi/" + Uri.EscapeDataString(id) + "/hqdefault.jpg");
            request.SendWebRequest().completed += _ =>
            {
                try
                {
                    if (request.result != UnityWebRequest.Result.Success) return;
                    var picture = DownloadHandlerTexture.GetContent(request);
                    if (picture == null) return;
                    youtubeStills[id] = picture;
                    if (image.panel != null) image.image = picture;
                }
                finally { request.Dispose(); }
            };
            return element;
        }

        void ExpandHotspotVideo()
        {
            if (videoOverlay != null || videoHotspot == null) return;
            navigation.ReleasePointer();
            videoOverlay = Box("modal-overlay");
            var frame = Box("hotspot-video-large");
            var controls = Box("actions");
            controls.Add(Label(videoHotspot.title, "panel-title"));
            var close = Button("Close video", CloseHotspotVideo);
            controls.Add(close);
            frame.Add(controls);
            largeVideoSurface = CreateVideoSurface(out largeVideoImage, out largeVideoStatus);
            frame.Add(largeVideoSurface);
            if (videoHotspot.video.youtubeId == null) AddLocalVideoTransport(frame);
            videoOverlay.Add(frame); root.Add(videoOverlay);
            shell?.PushEscape(EscapeVideo);
            largeVideoImage.image = localVideo?.texture;
            SetVideoStatus(videoStatus);
            close.Focus();
        }

        void AddLocalVideoTransport(VisualElement frame)
        {
            var transport = Box("hotspot-video-transport");
            videoRewind = Button("−10 s", () => QueueVideoSeek(VideoPosition - 10));
            videoPlayPause = Button("Pause", ToggleLocalVideo, "primary");
            videoForward = Button("+10 s", () => QueueVideoSeek(VideoPosition + 10));
            videoRewind.tooltip = "Rewind 10 seconds";
            videoForward.tooltip = "Forward 10 seconds";
            transport.Add(videoRewind);
            transport.Add(videoPlayPause);
            transport.Add(videoForward);

            videoTimeline = new Slider(0f, 1f) { pageSize = 0f, tooltip = "Video position" };
            videoTimeline.AddToClassList("hotspot-video-timeline");
            videoTimeline.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button == 0) draggingTimeline = true;
            }, TrickleDown.TrickleDown);
            videoTimeline.RegisterCallback<PointerUpEvent>(_ => FinishTimelineDrag(), TrickleDown.TrickleDown);
            videoTimeline.RegisterCallback<PointerCaptureOutEvent>(_ => FinishTimelineDrag());
            videoTimeline.RegisterCallback<PointerCancelEvent>(_ => FinishTimelineDrag());
            videoTimeline.RegisterValueChangedCallback(evt =>
            {
                if (!draggingTimeline) QueueVideoSeek(evt.newValue);
            });
            videoTime = Label("", "hotspot-video-time");
            transport.Add(videoTimeline);
            transport.Add(videoTime);
            frame.Add(transport);
            UpdateVideoTransport();
        }

        double VideoDuration => localVideo != null && localVideo.isPrepared && !double.IsInfinity(localVideo.length) && localVideo.length > 0
            ? localVideo.length : 0;
        double VideoPosition => queuedVideoSeek ?? activeVideoSeek ?? (videoEnded ? VideoDuration : localVideo?.time ?? 0);
        bool CanSeekVideo => !videoFailed && VideoDuration > 0 && localVideo.canSetTime;

        void FinishTimelineDrag()
        {
            if (!draggingTimeline || videoTimeline == null) return;
            draggingTimeline = false;
            QueueVideoSeek(videoTimeline.value);
        }

        void QueueVideoSeek(double time)
        {
            if (!CanSeekVideo) return;
            if (videoEnded) videoPaused = true;
            videoEnded = false;
            queuedVideoSeek = Math.Min(VideoDuration, Math.Max(0, time));
        }

        void ToggleLocalVideo()
        {
            if (videoFailed || localVideo == null || !localVideo.isPrepared) return;
            if (videoEnded)
            {
                QueueVideoSeek(0);
                videoEnded = false;
                videoPaused = false;
            }
            else videoPaused = !videoPaused;
            UpdateVideoTransport();
        }

        void UpdateVideoTransport()
        {
            if (videoTimeline == null) return;
            videoPlayPause.SetEnabled(!videoFailed && localVideo != null && localVideo.isPrepared);
            videoPlayPause.text = videoPaused || videoEnded ? "Play" : "Pause";
            bool seek = CanSeekVideo;
            videoRewind.SetEnabled(seek);
            videoForward.SetEnabled(seek);
            videoTimeline.SetEnabled(seek);
            videoTimeline.highValue = (float)Math.Max(VideoDuration, 1);
            if (!draggingTimeline) videoTimeline.SetValueWithoutNotify((float)VideoPosition);
            var time = FormatVideoTime(videoTimeline.value) + " / " + FormatVideoTime(VideoDuration);
            if (videoTime.text != time) videoTime.text = time;
        }

        static string FormatVideoTime(double seconds)
        {
            var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
        }

        // Esc on the large view closes only the large view: it is the top Studio window, over the card.
        bool EscapeVideo()
        {
            if (videoOverlay == null) return false;
            CloseHotspotVideo(); return true;
        }

        void CloseHotspotVideo()
        {
            shell?.PopEscape(EscapeVideo);
            videoOverlay?.RemoveFromHierarchy();
            videoOverlay = largeVideoSurface = null;
            largeVideoImage = null;
            largeVideoStatus = null;
            videoPlayPause = videoRewind = videoForward = null;
            videoTimeline = null; videoTime = null;
            draggingTimeline = false;
        }

        void SetVideoStatus(string message)
        {
            videoStatus = message;
            if (inlineVideoStatus != null)
            {
                inlineVideoStatus.text = message ?? "";
                inlineVideoStatus.style.display = message == null ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (largeVideoStatus != null)
            {
                largeVideoStatus.text = message ?? "";
                largeVideoStatus.style.display = message == null ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        void UpdateHotspotVideo()
        {
            if (videoHotspot == null) return;
            if (videoFailed) return;
            bool expanded = videoOverlay != null;
            var surface = expanded ? largeVideoSurface : videoSurface;
            var bounds = surface.worldBound;
            var clip = expanded ? root.worldBound : PreviewLayout && sceneCard != null ? sceneCard.BodyViewport.worldBound : inspector.contentViewport.worldBound;
            bool visible = modal == null && !busy && surface.panel != null && (expanded || DetailsOpen) &&
                bounds.width >= 1f && bounds.height >= 1f &&
                clip.Contains(bounds.min + Vector2.one) && clip.Contains(bounds.max - Vector2.one);
            if (videoHotspot.video.youtubeId != null)
            {
                // In Preview a YouTube video plays only in the large view; the card shows its still.
                UpdateYoutubeVideo(visible && (expanded || !PreviewLayout), bounds, expanded);
                return;
            }
            if (visible && localVideo == null) PrepareLocalVideo();
            if (localVideo != null && localVideo.isPrepared)
            {
                if ((visible != videoWasVisible || expanded != videoWasExpanded) && localVideo.audioTrackCount > 0)
                    localVideo.SetDirectAudioMute(0, !expanded);
                if (queuedVideoSeek.HasValue && !activeVideoSeek.HasValue)
                {
                    var target = queuedVideoSeek.Value;
                    queuedVideoSeek = null;
                    if (Math.Abs(localVideo.time - target) > .02)
                    {
                        activeVideoSeek = target;
                        localVideo.time = target;
                    }
                }
                bool shouldPlay = visible && !videoPaused && !videoEnded;
                if (shouldPlay != videoPlayRequested)
                {
                    videoPlayRequested = shouldPlay;
                    if (shouldPlay) localVideo.Play();
                    else localVideo.Pause();
                }
                if (inlineVideoImage.image != localVideo.texture) inlineVideoImage.image = localVideo.texture;
                if (largeVideoImage != null && largeVideoImage.image != localVideo.texture) largeVideoImage.image = localVideo.texture;
                videoWasVisible = visible;
                videoWasExpanded = expanded;
            }
            UpdateVideoTransport();
        }

        void PrepareLocalVideo()
        {
            try
            {
                string file = videoHotspot.video.LocalFile;
                string path = pendingVideos == null ? null : LocalPaths.Resolve(pendingVideos, file);
                if (!File.Exists(path))
                    path = projectDirectory == null ? null : LocalPaths.Resolve(projectDirectory, file);
                if (!File.Exists(path)) throw new FileNotFoundException("The video file is missing from the project.");
                localVideo = gameObject.AddComponent<VideoPlayer>();
                localVideo.playOnAwake = false;
                localVideo.source = VideoSource.Url;
                localVideo.renderMode = VideoRenderMode.APIOnly;
                localVideo.audioOutputMode = VideoAudioOutputMode.Direct;
                localVideo.url = new Uri(path).AbsoluteUri;
                localVideo.prepareCompleted += source => { if (source == localVideo) SetVideoStatus(null); };
                localVideo.errorReceived += (source, _) =>
                {
                    if (source == localVideo) FailVideo("This video could not be played. Try an H.264 MP4 file.");
                };
                localVideo.seekCompleted += source => { if (source == localVideo) activeVideoSeek = null; };
                localVideo.loopPointReached += source =>
                {
                    if (source != localVideo) return;
                    videoEnded = true;
                    videoPlayRequested = false;
                };
                localVideo.Prepare();
            }
            catch (Exception error) { FailVideo(error.Message); }
        }

        void UpdateYoutubeVideo(bool visible, Rect bounds, bool expanded)
        {
            if (visible && youtubeVideo == null)
            {
                if (Application.isEditor)
                {
                    FailVideo("Play this YouTube link in the Windows application, or open it on YouTube.");
                    return;
                }
                try
                {
                    youtubeVideo = new YoutubeVideoHost(videoHotspot.video.youtubeId);
                    youtubeDeadline = Time.realtimeSinceStartup + 25f;
                }
                catch (Exception error) { FailVideo(error.Message); return; }
            }
            if (youtubeVideo == null) return;
            try
            {
                youtubeVideo.Update(visible, bounds, root.worldBound, expanded);
                while (youtubeVideo.TryRead(out var state))
                {
                    if (state == "playing" || state == "blocked") SetVideoStatus(null);
                    if (state.StartsWith("error:", StringComparison.Ordinal))
                    {
                        FailVideo("YouTube could not play this video here. Use Open on YouTube. (" + state.Substring(6) + ")");
                        return;
                    }
                }
                if (visible && videoStatus != null && Time.realtimeSinceStartup > youtubeDeadline)
                    FailVideo("YouTube took too long to load. Use Open on YouTube to try the video in your browser.");
            }
            catch (Exception error) { FailVideo(error.Message); }
        }

        void FailVideo(string message)
        {
            videoFailed = true;
            if (localVideo != null) localVideo.Stop();
            youtubeVideo?.Dispose(); youtubeVideo = null;
            SetVideoStatus(message);
            UpdateVideoTransport();
        }

        void ResetHotspotVideo()
        {
            CloseHotspotVideo();
            if (localVideo != null) { localVideo.Stop(); Destroy(localVideo); localVideo = null; }
            youtubeVideo?.Dispose(); youtubeVideo = null;
            videoPreview = videoSurface = null;
            inlineVideoImage = null; inlineVideoStatus = null;
            videoHotspot = null; videoStatus = null;
            videoFailed = videoWasVisible = videoWasExpanded = false;
            videoPaused = videoEnded = videoPlayRequested = false;
            queuedVideoSeek = activeVideoSeek = null;
        }

        void ClearPendingVideos()
        {
            if (pendingVideos == null) return;
            try { if (Directory.Exists(pendingVideos)) Directory.Delete(pendingVideos, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            pendingVideos = null;
        }
    }
}
