using UnityEngine;

// Keeps the objects the scripts make while playing in one place in the Hierarchy, under
// "Runtime (made by scripts)", sorted into groups (the city, saving, passive income timers, streak effects).
// UI made by scripts stays under the Canvas, grouped too (see CityView's "City UI (runtime)").
public static class RuntimeObjects
{
    public const string RootName = "Runtime (made by scripts)";
    private static Transform _root;

    public static Transform Root
    {
        get
        {
            if (_root == null)
            {
                GameObject existing = GameObject.Find(RootName);
                _root = existing != null ? existing.transform : new GameObject(RootName).transform;
            }
            return _root;
        }
    }

    // A child of the runtime root with this name, made the first time it's asked for.
    public static Transform Group(string name)
    {
        Transform group = Root.Find(name);
        if (group == null)
        {
            group = new GameObject(name).transform;
            group.SetParent(Root, false);
        }
        return group;
    }
}
