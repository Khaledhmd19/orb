using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Orb.Native;

[GeneratedComInterface]
[Guid("0000010e-0000-0000-C000-000000000046")]
internal partial interface IDataObjectCom
{
    [PreserveSig]
    int GetData(in FORMATETC format, out STGMEDIUM medium);

    [PreserveSig]
    int GetDataHere(in FORMATETC format, ref STGMEDIUM medium);

    [PreserveSig]
    int QueryGetData(in FORMATETC format);

    [PreserveSig]
    int GetCanonicalFormatEtc(in FORMATETC format, out FORMATETC result);

    [PreserveSig]
    int SetData(in FORMATETC format, in STGMEDIUM medium, [MarshalAs(UnmanagedType.Bool)] bool release);

    [PreserveSig]
    int EnumFormatEtc(uint direction, out nint enumerator);

    [PreserveSig]
    int DAdvise(in FORMATETC format, uint flags, nint sink, out uint connection);

    [PreserveSig]
    int DUnadvise(uint connection);

    [PreserveSig]
    int EnumDAdvise(out nint enumerator);
}

[GeneratedComInterface]
[Guid("00000122-0000-0000-C000-000000000046")]
internal partial interface IDropTargetCom
{
    [PreserveSig]
    int DragEnter(IDataObjectCom dataObject, uint keyState, POINT point, ref uint effect);

    [PreserveSig]
    int DragOver(uint keyState, POINT point, ref uint effect);

    [PreserveSig]
    int DragLeave();

    [PreserveSig]
    int Drop(IDataObjectCom dataObject, uint keyState, POINT point, ref uint effect);
}

[GeneratedComInterface]
[Guid("00000121-0000-0000-C000-000000000046")]
internal partial interface IDropSourceCom
{
    [PreserveSig]
    int QueryContinueDrag([MarshalAs(UnmanagedType.Bool)] bool escapePressed, uint keyState);

    [PreserveSig]
    int GiveFeedback(uint effect);
}

[GeneratedComInterface]
[Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
internal partial interface IShellItemImageFactoryCom
{
    [PreserveSig]
    int GetImage(SIZE size, uint flags, out nint bitmap);
}

[GeneratedComClass]
internal sealed partial class DropTarget : IDropTargetCom
{
    public Func<IReadOnlyList<string>, bool>? Entered { get; set; }
    public Action? Left { get; set; }
    public Action<IReadOnlyList<string>>? Dropped { get; set; }

    private bool _accept;

    public int DragEnter(IDataObjectCom dataObject, uint keyState, POINT point, ref uint effect)
    {
        var paths = DragDrop.ReadPaths(dataObject);
        _accept = paths.Count > 0 && (Entered?.Invoke(paths) ?? false);
        effect = _accept ? Ole32.DROPEFFECT_COPY : Ole32.DROPEFFECT_NONE;
        return 0;
    }

    public int DragOver(uint keyState, POINT point, ref uint effect)
    {
        effect = _accept ? Ole32.DROPEFFECT_COPY : Ole32.DROPEFFECT_NONE;
        return 0;
    }

    public int DragLeave()
    {
        if (_accept) Left?.Invoke();
        _accept = false;
        return 0;
    }

    public int Drop(IDataObjectCom dataObject, uint keyState, POINT point, ref uint effect)
    {
        var paths = DragDrop.ReadPaths(dataObject);
        if (_accept && paths.Count > 0)
        {
            Dropped?.Invoke(paths);
            effect = Ole32.DROPEFFECT_COPY;
        }
        else
        {
            Left?.Invoke();
            effect = Ole32.DROPEFFECT_NONE;
        }
        _accept = false;
        return 0;
    }
}

[GeneratedComClass]
internal sealed partial class DropSource : IDropSourceCom
{
    public int QueryContinueDrag(bool escapePressed, uint keyState)
    {
        if (escapePressed) return Ole32.DRAGDROP_S_CANCEL;
        if ((keyState & 1) == 0) return Ole32.DRAGDROP_S_DROP;
        return 0;
    }

    public int GiveFeedback(uint effect) => Ole32.DRAGDROP_S_USEDEFAULTCURSORS;
}

internal static unsafe class DragDrop
{
    private static readonly StrategyBasedComWrappers Wrappers = new();
    private static nint s_targetPtr;
    private static DropTarget? s_target;

    public static bool Register(nint hwnd, DropTarget target)
    {
        Ole32.OleInitialize(0);
        s_target = target;
        var unknown = Wrappers.GetOrCreateComInterfaceForObject(target, CreateComInterfaceFlags.None);
        var iid = Ole32.IID_IDropTarget;
        var hr = Marshal.QueryInterface(unknown, in iid, out s_targetPtr);
        Marshal.Release(unknown);
        if (hr != 0) return false;
        return Ole32.RegisterDragDrop(hwnd, s_targetPtr) == 0;
    }

    public static void Revoke(nint hwnd)
    {
        Ole32.RevokeDragDrop(hwnd);
        if (s_targetPtr != 0)
        {
            Marshal.Release(s_targetPtr);
            s_targetPtr = 0;
        }
        s_target = null;
    }

    public static IReadOnlyList<string> ReadPaths(IDataObjectCom data)
    {
        var format = new FORMATETC { cfFormat = (ushort)User32.CF_HDROP, ptd = 0, dwAspect = 1, lindex = -1, tymed = 1 };
        if (data.GetData(in format, out var medium) != 0) return [];
        try
        {
            if (medium.tymed != 1 || medium.handle == 0) return [];
            var count = Shell32X.DragQueryFile(medium.handle, 0xFFFFFFFF, null, 0);
            var list = new List<string>((int)count);
            for (uint i = 0; i < count; i++)
            {
                var length = Shell32X.DragQueryFile(medium.handle, i, null, 0);
                if (length == 0) continue;
                var buffer = new char[length + 1];
                fixed (char* p = buffer)
                {
                    Shell32X.DragQueryFile(medium.handle, i, p, length + 1);
                }
                list.Add(new string(buffer, 0, (int)length));
            }
            return list;
        }
        finally
        {
            Ole32.ReleaseStgMedium(ref medium);
        }
    }

    public static uint StartDrag(IReadOnlyList<string> paths)
    {
        var items = new List<nint>();
        nint array = 0;
        nint dataObject = 0;
        nint source = 0;
        try
        {
            foreach (var path in paths)
            {
                if (Shell32X.SHParseDisplayName(path, 0, out var absolute, 0, out _) == 0 && absolute != 0) items.Add(absolute);
            }
            if (items.Count == 0) return Ole32.DROPEFFECT_NONE;
            int created;
            fixed (nint* p = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(items)) created = Shell32X.SHCreateShellItemArrayFromIDLists((uint)items.Count, p, out array);
            if (created != 0) return Ole32.DROPEFFECT_NONE;
            var iid = Ole32.IID_IDataObject;
            var handler = Shell32X.BHID_DataObject;
            var bind = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, Guid*, nint*, int>)(*(void***)array)[3];
            if (bind(array, 0, &handler, &iid, &dataObject) != 0) return Ole32.DROPEFFECT_NONE;
            if (Environment.GetEnvironmentVariable("ORB_DIAG") == "1")
            {
                var probe = (IDataObjectCom)Wrappers.GetOrCreateObjectForComInstance(dataObject, CreateObjectFlags.None);
                Log.Info($"diag dataobject paths={string.Join("|", ReadPaths(probe))}");
            }
            var unknown = Wrappers.GetOrCreateComInterfaceForObject(new DropSource(), CreateComInterfaceFlags.None);
            var sourceIid = Ole32.IID_IDropSource;
            var hr = Marshal.QueryInterface(unknown, in sourceIid, out source);
            Marshal.Release(unknown);
            if (hr != 0) return Ole32.DROPEFFECT_NONE;
            Ole32.DoDragDrop(dataObject, source, Ole32.DROPEFFECT_COPY | Ole32.DROPEFFECT_MOVE | Ole32.DROPEFFECT_LINK, out var effect);
            return effect;
        }
        finally
        {
            foreach (var item in items) Ole32.CoTaskMemFree(item);
            if (array != 0) Marshal.Release(array);
            if (dataObject != 0) Marshal.Release(dataObject);
            if (source != 0) Marshal.Release(source);
        }
    }

    public static (byte[] Pixels, int Width, int Height)? Thumbnail(string path, int size)
    {
        var iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
        var iidItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
        if (Shell32X.SHCreateItemFromParsingName(path, 0, in iidItem, out var item) != 0 || item == 0) return null;
        nint factoryPtr = 0;
        nint bitmap = 0;
        try
        {
            if (Marshal.QueryInterface(item, in iid, out factoryPtr) != 0) return null;
            var factory = (IShellItemImageFactoryCom)Wrappers.GetOrCreateObjectForComInstance(factoryPtr, CreateObjectFlags.None);
            const uint BiggerSizeOk = 0x1;
            var hr = factory.GetImage(new SIZE { cx = size, cy = size }, BiggerSizeOk, out bitmap);
            if (hr != 0 || bitmap == 0) return null;
            return ReadBitmap(bitmap);
        }
        catch (Exception ex)
        {
            Log.Error("thumbnail", ex);
            return null;
        }
        finally
        {
            if (bitmap != 0) Gdi32.DeleteObject(bitmap);
            if (factoryPtr != 0) Marshal.Release(factoryPtr);
            Marshal.Release(item);
        }
    }

    private static (byte[] Pixels, int Width, int Height)? ReadBitmap(nint bitmap)
    {
        BITMAP info = default;
        if (Gdi32.GetObjectW(bitmap, sizeof(BITMAP), &info) == 0 || info.bmWidth <= 0 || info.bmHeight <= 0) return null;
        var w = info.bmWidth;
        var h = info.bmHeight;
        var header = new BITMAPINFOHEADER { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        var pixels = new byte[w * h * 4];
        var dc = User32.GetDC(0);
        try
        {
            fixed (byte* p = pixels)
            {
                if (Gdi32.GetDIBits(dc, bitmap, 0, (uint)h, p, &header, 0) == 0) return null;
            }
        }
        finally
        {
            User32.ReleaseDC(0, dc);
        }
        var hasAlpha = false;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0)
            {
                hasAlpha = true;
                break;
            }
        }
        if (!hasAlpha)
        {
            for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        }
        return (pixels, w, h);
    }
}
