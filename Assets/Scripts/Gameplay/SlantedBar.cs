using UnityEngine;
using UnityEngine.UI;

// A plain bar whose top is shifted sideways by Lean (right when it's positive) while its ends stay level: the 45
// degree circuits. It fills its whole rectangle, which has to be wide enough for the bar and the shift together.
[RequireComponent(typeof(CanvasRenderer))]
public class SlantedBar : MaskableGraphic
{
    private float _lean;

    public float Lean
    {
        get => _lean;
        set
        {
            if (Mathf.Approximately(_lean, value)) return;
            _lean = value;
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        float shift = Mathf.Min(Mathf.Abs(_lean), r.width), width = r.width - shift;
        float bottom = _lean >= 0f ? r.xMin : r.xMin + shift, top = _lean >= 0f ? r.xMin + shift : r.xMin;
        vh.AddVert(new Vector3(bottom, r.yMin), color, Vector2.zero);
        vh.AddVert(new Vector3(top, r.yMax), color, Vector2.up);
        vh.AddVert(new Vector3(top + width, r.yMax), color, Vector2.one);
        vh.AddVert(new Vector3(bottom + width, r.yMin), color, Vector2.right);
        vh.AddTriangle(0, 1, 2);
        vh.AddTriangle(2, 3, 0);
    }
}
