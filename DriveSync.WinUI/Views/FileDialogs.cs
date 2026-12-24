using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;

namespace DriveSync.WinUI.Views
{
    /// <summary>
    /// Windows' own Open and Save As dialogs, offered as the WPF app had them: Title, FileName,
    /// Filter ("Text files|*.txt|All files|*.*"), FileNames, FolderName. WinUI's pickers make an
    /// empty file the moment a name is chosen, and cannot take a folder by its path alone, so the
    /// dialogs Windows itself shows are asked for directly. Nothing is written by asking.
    /// </summary>
    public abstract class FileDialogBase
    {
        public string Title { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public string Filter { get; set; } = string.Empty;

        public string DefaultExt { get; set; } = string.Empty;

        /// <summary>As in WPF: the filter's extension is added to a name typed without one. Always so here.</summary>
        public bool AddExtension { get; set; } = true;

        public string InitialDirectory { get; set; } = string.Empty;

        /// <summary>The window the dialog sits in front of; the one in front when not given.</summary>
        public Window? Owner { get; set; }

        protected abstract bool IsSave { get; }

        protected virtual uint Options => FileDialogNative.FosForceFileSystem | FileDialogNative.FosNoChangeDir | FileDialogNative.FosPathMustExist;

        protected abstract void Take(FileDialogNative.IFileDialog dialog);

        /// <summary>True once something was chosen, false when the dialog was closed without.</summary>
        public Task<bool?> ShowDialogAsync() => Task.FromResult<bool?>(Show());

        private bool Show()
        {
            var dialog = IsSave
                ? (FileDialogNative.IFileDialog)new FileDialogNative.FileSaveDialogRcw()
                : (FileDialogNative.IFileDialog)new FileDialogNative.FileOpenDialogRcw();

            try
            {
                dialog.GetOptions(out var options);
                dialog.SetOptions(options | Options);

                if (!string.IsNullOrEmpty(Title))
                {
                    dialog.SetTitle(Title);
                }

                var specs = Specs(Filter);
                if (specs.Length > 0)
                {
                    dialog.SetFileTypes((uint)specs.Length, specs);
                    dialog.SetFileTypeIndex(1);
                }

                var extension = !string.IsNullOrEmpty(DefaultExt)
                    ? DefaultExt.TrimStart('.')
                    : specs.Select(s => s.Spec.Split(';')[0].Trim()).Where(e => e.StartsWith("*.") && e.IndexOf('*', 2) < 0 && e != "*.*")
                        .Select(e => e.Substring(2)).FirstOrDefault();
                if (IsSave && !string.IsNullOrEmpty(extension))
                {
                    dialog.SetDefaultExtension(extension);
                }

                var start = !string.IsNullOrEmpty(InitialDirectory)
                    ? InitialDirectory
                    : Path.IsPathRooted(FileName) ? Path.GetDirectoryName(FileName) : null;
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start) &&
                    FileDialogNative.SHCreateItemFromParsingName(start, IntPtr.Zero, typeof(FileDialogNative.IShellItem).GUID, out var folder) == 0)
                {
                    dialog.SetFolder(folder);
                }

                if (!string.IsNullOrEmpty(FileName))
                {
                    dialog.SetFileName(Path.IsPathRooted(FileName) ? Path.GetFileName(FileName) : FileName);
                }

                var hr = dialog.Show(Ui.Handle(Owner ?? Ui.Front));
                if (hr != 0)
                {
                    return false;
                }

                Take(dialog);
                return true;
            }
            catch (COMException ex)
            {
                Serilog.Log.Warning(ex, "Windows' file dialog could not be shown");
                return false;
            }
            finally
            {
                Marshal.FinalReleaseComObject(dialog);
            }
        }

        private static FileDialogNative.FilterSpec[] Specs(string filter)
        {
            var parts = (filter ?? string.Empty).Split('|');
            var specs = new List<FileDialogNative.FilterSpec>();
            for (var i = 0; i + 1 < parts.Length; i += 2)
            {
                specs.Add(new FileDialogNative.FilterSpec { Name = parts[i], Spec = parts[i + 1] });
            }

            return specs.ToArray();
        }

        protected static string PathOf(FileDialogNative.IShellItem item)
        {
            item.GetDisplayName(FileDialogNative.SigdnFileSysPath, out var pointer);
            try
            {
                return Marshal.PtrToStringUni(pointer) ?? string.Empty;
            }
            finally
            {
                Marshal.FreeCoTaskMem(pointer);
            }
        }
    }

    /// <summary>Asks for a name to save under. Nothing is made by asking; whether to replace a file is the caller's.</summary>
    public sealed class SaveFileDialog : FileDialogBase
    {
        /// <summary>Whether Windows asks before a file of that name is chosen. On, as in WPF.</summary>
        public bool OverwritePrompt { get; set; } = true;

        protected override bool IsSave => true;

        protected override uint Options => base.Options | (OverwritePrompt ? FileDialogNative.FosOverwritePrompt : 0);

        protected override void Take(FileDialogNative.IFileDialog dialog)
        {
            dialog.GetResult(out var item);
            FileName = PathOf(item);
        }
    }

    /// <summary>Asks for one file or several to open.</summary>
    public sealed class OpenFileDialog : FileDialogBase
    {
        public bool Multiselect { get; set; }

        public string[] FileNames { get; private set; } = Array.Empty<string>();

        protected override bool IsSave => false;

        protected override uint Options => base.Options | FileDialogNative.FosFileMustExist | (Multiselect ? FileDialogNative.FosAllowMultiSelect : 0);

        protected override void Take(FileDialogNative.IFileDialog dialog)
        {
            var open = (FileDialogNative.IFileOpenDialog)dialog;
            open.GetResults(out var items);
            items.GetCount(out var count);
            var names = new List<string>();
            for (uint i = 0; i < count; i++)
            {
                items.GetItemAt(i, out var item);
                names.Add(PathOf(item));
            }

            FileNames = names.ToArray();
            FileName = names.FirstOrDefault() ?? string.Empty;
        }
    }

    /// <summary>Asks for a folder.</summary>
    public sealed class OpenFolderDialog : FileDialogBase
    {
        public string FolderName { get; private set; } = string.Empty;

        protected override bool IsSave => false;

        protected override uint Options => base.Options | FileDialogNative.FosPickFolders;

        protected override void Take(FileDialogNative.IFileDialog dialog)
        {
            dialog.GetResult(out var item);
            FolderName = PathOf(item);
            FileName = FolderName;
        }
    }

    public static class FileDialogNative
    {
        public const uint FosOverwritePrompt = 0x2;
        public const uint FosNoChangeDir = 0x8;
        public const uint FosPickFolders = 0x20;
        public const uint FosForceFileSystem = 0x40;
        public const uint FosAllowMultiSelect = 0x200;
        public const uint FosPathMustExist = 0x800;
        public const uint FosFileMustExist = 0x1000;
        public const uint SigdnFileSysPath = 0x80058000;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct FilterSpec
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string Name;
            [MarshalAs(UnmanagedType.LPWStr)] public string Spec;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr bindContext, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        public class FileOpenDialogRcw
        {
        }

        [ComImport, Guid("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B")]
        public class FileSaveDialogRcw
        {
        }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray)] FilterSpec[] filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem item);
            void SetFolder(IShellItem item);
            void GetFolder(out IShellItem item);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
            void AddPlace(IShellItem item, int place);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr filter);
        }

        [ComImport, Guid("d57c7288-d4ad-4768-be02-9d969532d960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IFileOpenDialog : IFileDialog
        {
            [PreserveSig] new int Show(IntPtr parent);
            new void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray)] FilterSpec[] filters);
            new void SetFileTypeIndex(uint index);
            new void GetFileTypeIndex(out uint index);
            new void Advise(IntPtr events, out uint cookie);
            new void Unadvise(uint cookie);
            new void SetOptions(uint options);
            new void GetOptions(out uint options);
            new void SetDefaultFolder(IShellItem item);
            new void SetFolder(IShellItem item);
            new void GetFolder(out IShellItem item);
            new void GetCurrentSelection(out IShellItem item);
            new void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            new void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            new void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            new void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            new void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            new void GetResult(out IShellItem item);
            new void AddPlace(IShellItem item, int place);
            new void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            new void Close(int hr);
            new void SetClientGuid(ref Guid guid);
            new void ClearClientData();
            new void SetFilter(IntPtr filter);
            void GetResults(out IShellItemArray items);
            void GetSelectedItems(out IShellItemArray items);
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItem
        {
            void BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid riid, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint form, out IntPtr name);
            void GetAttributes(uint mask, out uint attributes);
            void Compare(IShellItem other, uint hint, out int order);
        }

        [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItemArray
        {
            void BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid riid, out IntPtr result);
            void GetPropertyStore(int flags, ref Guid riid, out IntPtr store);
            void GetPropertyDescriptionList(IntPtr key, ref Guid riid, out IntPtr list);
            void GetAttributes(int flags, uint mask, out uint attributes);
            void GetCount(out uint count);
            void GetItemAt(uint index, out IShellItem item);
            void EnumItems(out IntPtr items);
        }
    }
}
