using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace WinCtl.Mcp.Native;

[GeneratedComInterface, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
    void BindToHandler(nint context, in Guid handler, in Guid iid, out IEnumShellItems items);
    void GetParent(out IShellItem parent);
    [PreserveSig] int GetDisplayName(uint kind, out nint name);
}

[GeneratedComInterface, Guid("70629033-e363-4a28-a567-0db78006e6d7")]
internal partial interface IEnumShellItems
{
    [PreserveSig] int Next(uint count, out IShellItem? item, out uint fetched);
}
