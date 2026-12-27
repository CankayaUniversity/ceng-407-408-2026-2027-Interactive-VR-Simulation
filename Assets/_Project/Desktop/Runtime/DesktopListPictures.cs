using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // The small pictures in the Scene Explorer and in the scene's list: a device's own picture, or one taken in the room.
    // Each is made once for a scene, one every other frame while the list shows, so opening the list does not wait.
    public sealed partial class DesktopBootstrap
    {
        readonly Dictionary<string, Texture2D> listPictures = new Dictionary<string, Texture2D>();
        readonly List<Texture2D> listTextures = new List<Texture2D>();
        readonly Queue<(Button Row, string Key, EquipmentDefinition Device, Func<Pose> View)> listPictureQueue = new Queue<(Button, string, EquipmentDefinition, Func<Pose>)>();

        Button WithPicture(Button row, string key, EquipmentDefinition device, Func<Pose> view)
        {
            row.AddToClassList("list-pictured");
            if (listPictures.TryGetValue(key, out var ready)) ShowListPicture(row, ready);
            else listPictureQueue.Enqueue((row, key, device, view));
            return row;
        }

        static void ShowListPicture(Button row, Texture2D picture)
        {
            if (picture != null) row.style.backgroundImage = new StyleBackground(picture);
        }

        void ClearListPictures()
        {
            listPictureQueue.Clear(); listPictures.Clear();
            foreach (var texture in listTextures) Destroy(texture);
            listTextures.Clear();
        }

        void UpdateListPictures()
        {
            if (listPictureQueue.Count == 0 || Time.frameCount % 2 != 0 || !(editing || drawer?.IsOpen == true)) return;
            if (busy || equipmentPractice != null || environment == null || navigation?.View == null || navigation.Moving) return;
            while (listPictureQueue.Count > 0)
            {
                var (row, key, device, view) = listPictureQueue.Dequeue();
                if (row.panel == null) continue;
                if (!listPictures.TryGetValue(key, out var picture))
                {
                    picture = device == null ? null : DeviceThumbnail.Load(device, StudioPaths.Library, listTextures);
                    if (picture == null && view?.Invoke() is Pose pose)
                    {
                        picture = ThumbnailCapture.Picture(navigation.View, pose, 144, 108);
                        if (picture != null) listTextures.Add(picture);
                    }
                    listPictures[key] = picture;
                }
                ShowListPicture(row, picture);
                return;
            }
        }
    }
}
