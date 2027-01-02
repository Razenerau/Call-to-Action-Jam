using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One box of the research tree: its title in the header, the illustration in the middle, and a progress bar
// under it. The small box next to it shows the bonus pigeons it gives. All boxes are copies of the prefab
// Assets/Prefabs/Research/Research Box: change the prefab to change every box, or one box in the scene to
// change only that one. Move boxes around in the scene: the lines between them follow.
public class ResearchBox : MonoBehaviour
{
    [Tooltip("The research item this box shows.")]
    public ResearchItem Item;

    [Header("Parts")]
    public Button Button;
    public Image Frame;
    public TextMeshProUGUI Title;
    public Image Illustration;
    [Tooltip("Shown instead of the title and illustration while the item is still hidden.")]
    public GameObject Hidden;
    public Image ProgressFill;
    public TextMeshProUGUI ProgressText;
    [Tooltip("The small bonus box next to it (hidden when the item gives no bonus).")]
    public GameObject Bonus;
    public TextMeshProUGUI BonusText;

    [Header("Colors of the frame")]
    public Color HiddenColor = new Color(0.22f, 0.22f, 0.26f);
    public Color WaitingColor = new Color(0.35f, 0.38f, 0.45f);
    public Color ReadyColor = new Color(0.2f, 0.55f, 0.95f);
    public Color ActiveColor = new Color(1f, 0.75f, 0.15f);
    public Color DoneColor = new Color(0.25f, 0.8f, 0.4f);

    public string HiddenTitle = "???";

    public void Refresh(ResearchTree tree)
    {
        if (tree == null || Item == null) return;
        bool done = tree.IsDone(Item);
        bool revealed = done || tree.IsRevealed(Item);
        bool active = tree.Active == Item;
        bool ready = tree.CanResearch(Item) && tree.CanAfford(Item);

        if (Title != null) Title.text = revealed ? Item.Title : HiddenTitle;
        if (Illustration != null)
        {
            Illustration.enabled = revealed && Item.Illustration != null;
            if (Item.Illustration != null && Illustration.sprite != Item.Illustration) Illustration.sprite = Item.Illustration;
        }
        if (Hidden != null) Hidden.SetActive(!revealed);

        if (Frame != null)
        {
            Color c = done ? DoneColor : active ? ActiveColor : ready ? ReadyColor : revealed ? WaitingColor : HiddenColor;
            if (active) c = Color.Lerp(c, Color.white, 0.25f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f)));
            Frame.color = c;
        }

        float fraction = tree.Fraction(Item);
        if (ProgressFill != null)
        {
            RectTransform fill = ProgressFill.rectTransform;
            fill.anchorMax = new Vector2(fraction, fill.anchorMax.y);
        }
        if (ProgressText != null)
            ProgressText.text = done ? "DONE" : !revealed ? "" :
                Item.PaidWithKills ? $"{Mathf.Min(tree.KillsToSpend, Item.KillsNeeded)} / {Item.KillsNeeded} kills" :
                Item.DataNeeded <= 0 ? "FREE" :
                $"{Adding.FormatBytesShort(tree.Progress(Item))} / {Adding.FormatBytesShort(Item.DataNeeded, false)}";

        int bonus = tree.BonusPigeons(Item);
        if (Bonus != null) Bonus.SetActive(bonus > 0 || Item.Pigeons > 0);
        if (BonusText != null) BonusText.text = revealed ? $"+{bonus + Item.Pigeons}" : "?";
    }
}
