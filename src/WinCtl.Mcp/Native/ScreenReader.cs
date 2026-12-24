using System.Runtime.InteropServices;
using WinCtl.Mcp.Core;

namespace WinCtl.Mcp.Native;

/// <summary>
/// Reads the labels and positions of controls through UI Automation, the interface that screen readers use.
/// Only a handful of its several hundred methods are needed, so they are called by their position in the COM
/// method table, as listed in UIAutomationClient.h.
/// </summary>
internal static unsafe partial class ScreenReader
{
    private static readonly Guid AutomationClass = new("e22ad333-b25f-460c-83d0-0581107395c9");
    private static readonly Guid AutomationInterface = new("34723aff-0c9d-49d0-9896-7ab52df8cd8a");

    private const int Release = 2;
    private const int ElementFromHandle = 6, ControlViewCondition = 18, CreateCacheRequest = 20, PutAutoSetFocus = 59; // IUIAutomation, IUIAutomation2
    private const int AddProperty = 3; // IUIAutomationCacheRequest
    private const int ArrayLength = 3, ArrayItem = 4; // IUIAutomationElementArray
    private const int FindAllBuildCache = 8, CachedValue = 12, CachedIsEnabled = 60, CachedIsOffscreen = 70, CachedBoundingRectangle = 75; // IUIAutomationElement
    internal const int CachedControlType = 53, CachedName = 55, CachedAutomationId = 61;

    private const int ToggleState = 30086;
    private static readonly int[] Properties = [30001, 30003, 30005, 30010, 30011, 30022, ToggleState];

    private static readonly Dictionary<int, string> Kinds = new()
    {
        [50000] = "button", [50002] = "checkbox", [50003] = "combo box", [50004] = "text box", [50005] = "link",
        [50007] = "list item", [50011] = "menu item", [50013] = "radio button", [50015] = "slider", [50019] = "tab",
        [50020] = "text", [50024] = "tree item", [50029] = "row", [50031] = "split button",
    };

    [LibraryImport("ole32")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid iid, out nint instance);

    /// <summary>Lists the enabled, visible, named controls in these windows, positioned relative to the origin.</summary>
    public static List<ScreenItem> Read(IEnumerable<nint> windows, int originX, int originY)
    {
        var items = new List<ScreenItem>();
        Visit(windows, [], element =>
        {
            if (Describe(element, originX, originY) is { } item) items.Add(item);
            return false;
        });
        // An open menu can be listed twice: as a window of its own, and inside the window that it belongs to.
        return [.. items.Distinct()];
    }

    /// <summary>Shows every control in these windows to the visitor. It returns true to keep one, and then has to free it.</summary>
    internal static void Visit(IEnumerable<nint> windows, int[] extra, Func<nint, bool> visitor)
    {
        nint automation = 0, condition = 0, cache = 0;
        try
        {
            automation = CreateAutomation();
            Marshal.ThrowExceptionForHR(Get(automation, ControlViewCondition, &condition));
            cache = CreateCache(automation, extra);

            foreach (var window in windows)
            {
                nint root = 0, found = 0;
                try
                {
                    var clock = Timing.Start();
                    // One cached query instead of several cross-process calls per control.
                    if (((delegate* unmanaged<nint, nint, nint*, int>)Method(automation, ElementFromHandle))(automation, window, &root) < 0 || root == 0) continue;
                    Timing.Log("ElementFromHandle", clock, window);
                    clock = Timing.Start();
                    if (((delegate* unmanaged<nint, int, nint, nint, nint*, int>)Method(root, FindAllBuildCache))(root, 4 /* descendants */, condition, cache, &found) < 0 || found == 0) continue;
                    int count;
                    if (Get(found, ArrayLength, &count) < 0) continue;
                    Timing.Log("FindAllBuildCache", clock, window, count);
                    for (var i = 0; i < count; i++)
                    {
                        nint element = 0;
                        if (((delegate* unmanaged<nint, int, nint*, int>)Method(found, ArrayItem))(found, i, &element) < 0 || element == 0) continue;
                        var keep = false;
                        try { keep = visitor(element); }
                        finally { if (!keep) Free(element); }
                    }
                }
                finally { Free(found); Free(root); }
            }
        }
        finally { Free(cache); Free(condition); Free(automation); }
    }

    internal static nint CreateAutomation()
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(AutomationClass, 0, 1 /* in-process */, AutomationInterface, out var automation));
        // By default, Windows first moves the focus to a control that is about to be operated, and waits up to two seconds for that.
        // The focus belongs to the user.
        _ = ((delegate* unmanaged<nint, int, int>)Method(automation, PutAutoSetFocus))(automation, 0);
        return automation;
    }

    /// <summary>The list of properties to fetch together with each control.</summary>
    internal static nint CreateCache(nint automation, params int[] extra)
    {
        nint cache = 0;
        Marshal.ThrowExceptionForHR(Get(automation, CreateCacheRequest, &cache));
        foreach (var property in Properties.Concat(extra))
            Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, int, int>)Method(cache, AddProperty))(cache, property));
        return cache;
    }

    internal static ScreenItem? Describe(nint element, int originX, int originY)
    {
        int type, enabled, offscreen;
        Win32.Rect box;
        if (Get(element, CachedControlType, &type) < 0 || !Kinds.TryGetValue(type, out var kind)) return null;
        if (Get(element, CachedIsEnabled, &enabled) < 0 || enabled == 0) return null;
        if (Get(element, CachedIsOffscreen, &offscreen) < 0 || offscreen != 0) return null;
        if (Get(element, CachedBoundingRectangle, &box) < 0 || box.Right <= box.Left || box.Bottom <= box.Top) return null;

        var name = Text(element, CachedName);
        var id = Text(element, CachedAutomationId);
        if (name.Length == 0 && (id.Length == 0 || kind == "text")) return null;
        return new(kind, name.Length > 0 ? name : id, id, (box.Left + box.Right) / 2 - originX, (box.Top + box.Bottom) / 2 - originY, IsOn(element), box.Bottom - box.Top);
    }

    private static bool? IsOn(nint element)
    {
        var value = stackalloc long[3]; // VARIANT: its type, then the number
        value[0] = value[1] = value[2] = 0;
        if (((delegate* unmanaged<nint, int, long*, int>)Method(element, CachedValue))(element, ToggleState, value) < 0) return null;
        // Other types hold no switch; an interface pointer means "not supported" and has to be released.
        if ((ushort)value[0] == 13) Free((nint)value[1]);
        return (ushort)value[0] == 3 ? (int)value[1] switch { 0 => false, 1 => true, _ => null } : null;
    }

    internal static string Text(nint element, int method)
    {
        nint text = 0;
        if (Get(element, method, &text) < 0 || text == 0) return "";
        try { return Marshal.PtrToStringBSTR(text).ReplaceLineEndings(" ").Trim(); }
        finally { Marshal.FreeBSTR(text); }
    }

    internal static void* Method(nint instance, int index) => (*(void***)instance)[index];

    internal static int Get(nint instance, int method, void* value) =>
        ((delegate* unmanaged<nint, void*, int>)Method(instance, method))(instance, value);

    internal static void Free(nint instance)
    {
        if (instance != 0) ((delegate* unmanaged<nint, uint>)Method(instance, Release))(instance);
    }
}
