using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

// Draws the streets with the tiles of the City Tiles set (Rule Tiles, animated water and grass) instead of
// painting them. The tiles live on Tilemaps far away from everything else (1 unit = 1 meter), and a camera
// of their own films the part under the street view into a picture that's shown behind the people, cars
// and trees. Only the chunks around the player are filled in, like the painted ones.
public class StreetTiles : MonoBehaviour
{
    // Where the tilemaps sit, far from anything else in the scene.
    private static readonly Vector3 Origin = new Vector3(40000f, 40000f, 0f);

    private CityTileSet _set;
    private StreetMap _map;
    private Tilemap _ground, _shadows, _decor;
    private Camera _camera;
    private RenderTexture _texture;
    private RawImage _image;
    private RectTransform _viewport, _world;
    private Canvas _canvas;
    private int _lastShown = -10;

    public static StreetTiles Create(CityTileSet set, RectTransform viewport, RectTransform world)
    {
        var go = new GameObject("Street Tiles (runtime)");
        go.transform.SetParent(RuntimeObjects.Group("City"), false);
        go.transform.position = Origin;
        var tiles = go.AddComponent<StreetTiles>();
        tiles.Build(set, viewport, world);
        return tiles;
    }

    private void Build(CityTileSet set, RectTransform viewport, RectTransform world)
    {
        _set = set;
        _viewport = viewport;
        _world = world;
        _canvas = viewport.GetComponentInParent<Canvas>();

        CityRuleTile.Roads.Clear();
        foreach (TileBase road in new[] { set.Road, set.RoadLineH, set.RoadLineV })
            if (road != null) CityRuleTile.Roads.Add(road);

        var grid = new GameObject("Grid").AddComponent<Grid>();
        grid.transform.SetParent(transform, false);
        grid.cellSize = Vector3.one;
        _ground = NewTilemap(grid.transform, "Ground", 0);
        _shadows = NewTilemap(grid.transform, "Building Shadows", 1);
        _decor = NewTilemap(grid.transform, "Small Things", 2);

        _camera = new GameObject("Street Tiles Camera").AddComponent<Camera>();
        _camera.transform.SetParent(transform, false);
        _camera.transform.localPosition = new Vector3(0f, 0f, -10f);
        _camera.orthographic = true;
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = new Color(0.1f, 0.1f, 0.12f, 1f);
        _camera.cullingMask = ~(1 << 5);   // everything but UI
        _camera.nearClipPlane = 0.1f;
        _camera.farClipPlane = 50f;
        _camera.depth = -100f;
        _camera.enabled = false;

        // The picture, behind the street world.
        var go = new GameObject("Street Tiles", typeof(RectTransform));
        go.transform.SetParent(viewport, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        rt.SetSiblingIndex(world.GetSiblingIndex());
        _image = go.AddComponent<RawImage>();
        _image.raycastTarget = false;
        _image.enabled = false;
    }

    private static Tilemap NewTilemap(Transform grid, string name, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(grid, false);
        var map = go.AddComponent<Tilemap>();
        var renderer = go.AddComponent<TilemapRenderer>();
        renderer.sortingOrder = order;
        renderer.mode = TilemapRenderer.Mode.Chunk;
        return map;
    }

    public void SetMap(StreetMap map)
    {
        _map = map;
        _ground.ClearAllTiles();
        _shadows.ClearAllTiles();
        _decor.ClearAllTiles();
    }

    // Fills in one chunk (StreetMap.ChunkSize meters square).
    public void FillChunk(int cx, int cy)
    {
        if (_map == null) return;
        int n = StreetMap.ChunkSize, x0 = cx * n, y0 = cy * n;
        var ground = new TileBase[n * n];
        var shadows = new TileBase[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int mx = x0 + x, my = y0 + y;
                StreetTile t = _map.Get(mx, my);
                int i = y * n + x;
                if (t == StreetTile.Building)
                {
                    int id = _map.Id(mx, my);
                    ground[i] = _set.Building(id < _map.BuildingColor.Count ? _map.BuildingColor[id] : 0xA0A0A8);
                    continue;
                }
                ground[i] = _set.Ground(t);
                if (t == StreetTile.Water) continue;
                bool w = _map.Get(mx - 1, my) == StreetTile.Building, north = _map.Get(mx, my + 1) == StreetTile.Building;
                shadows[i] = w && north ? (_set.ShadowNW != null ? _set.ShadowNW : _set.ShadowW) : w ? _set.ShadowW : north ? _set.ShadowN : null;
            }
        var bounds = new BoundsInt(x0, y0, 0, n, n, 1);
        _ground.SetTilesBlock(bounds, ground);
        _shadows.SetTilesBlock(bounds, shadows);

        var list = _map.DecorInChunk[_map.ChunkIndex(cx, cy)];
        if (list == null) return;
        foreach (int index in list)
        {
            StreetDecor d = _map.Decor[index];
            TileBase tile = _set.Decor(d.Type);
            if (tile == null) continue;
            // Each sits on the cell under its spot, nudged to the exact spot.
            var cell = new Vector3Int(Mathf.FloorToInt(d.X), Mathf.FloorToInt(d.Y), 0);
            _decor.SetTile(cell, tile);
            _decor.SetTileFlags(cell, TileFlags.None);
            _decor.SetTransformMatrix(cell, Matrix4x4.Translate(new Vector3(d.X - cell.x - 0.5f, d.Y - cell.y - 0.5f, 0f)));
        }
    }

    public void ClearChunk(int cx, int cy)
    {
        if (_map == null) return;
        int n = StreetMap.ChunkSize;
        var bounds = new BoundsInt(cx * n, cy * n, 0, n, n, 1);
        var empty = new TileBase[n * n];
        _ground.SetTilesBlock(bounds, empty);
        _shadows.SetTilesBlock(bounds, empty);
        var list = _map.DecorInChunk[_map.ChunkIndex(cx, cy)];
        if (list != null)
            foreach (int index in list)
            {
                StreetDecor d = _map.Decor[index];
                _decor.SetTile(new Vector3Int(Mathf.FloorToInt(d.X), Mathf.FloorToInt(d.Y), 0), null);
            }
    }

    // Points the camera at what the street view shows right now (call every frame while it's open).
    public void Show(float unitsPerMeter)
    {
        _lastShown = Time.frameCount;
        Rect view = _viewport.rect;
        if (view.width <= 1f || view.height <= 1f) return;
        float scale = _canvas != null ? _canvas.scaleFactor : 1f;
        int w = Mathf.Clamp(Mathf.RoundToInt(view.width * scale), 16, 4096), h = Mathf.Clamp(Mathf.RoundToInt(view.height * scale), 16, 4096);
        if (_texture == null || _texture.width != w || _texture.height != h)
        {
            if (_texture != null) { _camera.targetTexture = null; _texture.Release(); Destroy(_texture); }
            _texture = new RenderTexture(w, h, 16, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, name = "Street Tiles" };
            _camera.targetTexture = _texture;
            _image.texture = _texture;
        }
        // The middle of the viewport, in meters on the map (the world's (0, 0) is the map's corner).
        Vector2 middle = ((Vector2)_viewport.TransformPoint(view.center) - (Vector2)_world.position);
        Vector2 meters = (Vector2)_world.InverseTransformVector(middle) / unitsPerMeter;
        _camera.orthographicSize = view.height / unitsPerMeter * 0.5f;
        _camera.transform.localPosition = new Vector3(meters.x, meters.y, -10f);
        if (!_camera.enabled) _camera.enabled = true;
        if (!_image.enabled) _image.enabled = true;
    }

    private void LateUpdate()
    {
        // Stop filming once the street view isn't showing.
        if (_camera != null && _camera.enabled && Time.frameCount - _lastShown > 1)
        {
            _camera.enabled = false;
            if (_image != null) _image.enabled = false;
        }
    }

    private void OnDestroy()
    {
        if (_image != null) Destroy(_image.gameObject);
        if (_texture != null) { _texture.Release(); Destroy(_texture); }
    }
}
