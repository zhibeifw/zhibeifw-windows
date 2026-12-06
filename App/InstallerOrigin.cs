using System.Runtime.InteropServices;

namespace Zhibei.Desktop;

internal static class InstallerOrigin
{
    public static void RecordInternetSource(string file, Uri source)
    {
        var attachment = (IAttachmentExecute)new AttachmentServices();
        try
        {
            var appId = new Guid("1E55D5B0-8BDE-45B7-BA0C-61D8372E0D2D");
            attachment.SetClientGuid(ref appId);
            attachment.SetLocalPath(file);
            attachment.SetSource(source.AbsoluteUri);
            attachment.Save();
        }
        finally { Marshal.ReleaseComObject(attachment); }
    }

    [ComImport, Guid("4125DD96-E03A-4103-8F70-E0597D803B9C")]
    class AttachmentServices { }

    [ComImport, Guid("73DB1241-1E85-4581-8E4F-A81E1D0F8C57"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAttachmentExecute
    {
        void SetClientTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetClientGuid(ref Guid guid);
        void SetLocalPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void SetSource([MarshalAs(UnmanagedType.LPWStr)] string source);
        void SetReferrer([MarshalAs(UnmanagedType.LPWStr)] string referrer);
        void CheckPolicy();
        void Prompt(nint owner, int prompt, out int action);
        void Save();
    }
}
