using UnityEngine;

// What a kill item looks like (prefabs Art/Kill Item Pigeon, Trash Can, Manhole, Water and Vehicle), on the
// clicker screen and in the city. Drawn in canvas units around (0, 0), the size it has on the clicker screen
// (the city scales it with Kill Item Scale). The pigeon bobs; a trash can's Lid opens to swallow a human.
public class KillItemArt : MonoBehaviour
{
    [Tooltip("Trash can: turns open when a human is dropped in. Its pivot is the hinge.")]
    public RectTransform Lid;

    public static KillItemArt Build(Transform parent, KillZoneType type)
    {
        RectTransform root = PlaceholderShapes.AddEmpty(parent, ArtLibrary.KillItems[(int)type], Vector2.zero);
        KillItemArt art = root.gameObject.AddComponent<KillItemArt>();
        switch (type)
        {
            case KillZoneType.Pigeon:
                PlaceholderShapes.BuildPigeon(root, "Pigeon", 70f, Vector2.zero);
                break;

            case KillZoneType.TrashCan:
                var can = new Color(0.45f, 0.55f, 0.65f);
                PlaceholderShapes.AddImage(root, "Can", PlaceholderShapes.Square, can, new Vector2(70, 90), new Vector2(0, -5));
                for (int i = -1; i <= 1; i++)
                    PlaceholderShapes.AddImage(root, "Stripe", PlaceholderShapes.Square, PlaceholderShapes.Shade(can, 0.75f), new Vector2(6, 70), new Vector2(i * 18, -5));
                art.Lid = PlaceholderShapes.AddEmpty(root, "Lid Hinge", new Vector2(-42, 45));
                PlaceholderShapes.AddImage(art.Lid, "Lid", PlaceholderShapes.Square, PlaceholderShapes.Shade(can, 0.85f), new Vector2(84, 14), new Vector2(42, 0));
                break;

            case KillZoneType.Manhole:
                PlaceholderShapes.AddImage(root, "Rim", PlaceholderShapes.Circle, new Color(0.35f, 0.35f, 0.38f), new Vector2(104, 104), Vector2.zero);
                PlaceholderShapes.AddImage(root, "Hole", PlaceholderShapes.Circle, new Color(0.08f, 0.08f, 0.1f), new Vector2(88, 88), Vector2.zero);
                break;

            case KillZoneType.Water:
                PlaceholderShapes.AddImage(root, "Water", PlaceholderShapes.Circle, new Color(0.2f, 0.5f, 0.9f, 0.95f), new Vector2(160, 110), Vector2.zero);
                PlaceholderShapes.AddImage(root, "Shine", PlaceholderShapes.Circle, new Color(0.6f, 0.85f, 1f, 0.8f), new Vector2(50, 14), new Vector2(-30, 25));
                break;

            case KillZoneType.Vehicle:
                PlaceholderShapes.AddImage(root, "Road", PlaceholderShapes.Square, new Color(0.2f, 0.2f, 0.22f), new Vector2(260, 70), Vector2.zero);
                for (int i = -2; i <= 2; i++)
                    PlaceholderShapes.AddImage(root, "Line", PlaceholderShapes.Square, Color.white, new Vector2(24, 5), new Vector2(i * 50, 0));
                break;
        }
        return art;
    }
}
