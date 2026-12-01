using System.Collections.Generic;
using UnityEngine;

public static class OfficialNewsImageCache
{
    // Rapid repeated clicks may finish multiple downloads for the same card.
    public static Sprite KeepFirst(Sprite existing, Sprite incoming)
    {
        if (existing == null) return incoming;
        if (incoming != null && incoming != existing)
        {
            Texture2D texture = incoming.texture;
            Object.Destroy(incoming);
            if (texture != null && texture != existing.texture)
                Object.Destroy(texture);
        }
        return existing;
    }

    // Only a panel's four currently listed images are retained across refreshes.
    public static void ReleaseUnused(Sprite[] previous, Sprite[] current, Sprite displayed)
    {
        if (previous == null) return;
        var released = new HashSet<Sprite>();
        foreach (Sprite sprite in previous)
        {
            if (sprite == null || sprite == displayed || !released.Add(sprite)) continue;
            bool stillListed = false;
            if (current != null)
                foreach (Sprite active in current)
                    if (active == sprite) { stillListed = true; break; }
            if (stillListed) continue;

            Texture2D texture = sprite.texture;
            Object.Destroy(sprite);
            if (texture != null) Object.Destroy(texture);
        }
    }
}
