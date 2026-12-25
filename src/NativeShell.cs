using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.VisualBasic.FileIO;

namespace BinItOrKeepIt
{
    internal static class NativeShell
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int StrCmpLogicalW(string x, string y);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileExW(string lpExistingFileName, string lpNewFileName, uint dwFlags);

        private const uint MOVEFILE_COPY_ALLOWED = 0x00000002;
        private const uint MOVEFILE_WRITE_THROUGH = 0x00000008;
        private const int ERROR_FILE_EXISTS = 80;
        private const int ERROR_ALREADY_EXISTS = 183;

        public static void EnableDarkTitleBar(Window window)
        {
            if (window == null) return;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                int dark = 1;
                // DWMWA_USE_IMMERSIVE_DARK_MODE = 20 (Win10 20H1+ / Win11), fallback 19 (Win10 1903)
                if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
                }
            }
            catch
            {
                // Safe no-op on older OS builds
            }
        }

        public static int CompareNatural(string a, string b)
        {
            return StrCmpLogicalW(a ?? string.Empty, b ?? string.Empty);
        }

        public static void RevealInExplorer(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return;

            try
            {
                if (File.Exists(filePath))
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "explorer.exe";
                    psi.Arguments = string.Format("/select,\"{0}\"", filePath);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                else
                {
                    string dir = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = "explorer.exe";
                        psi.Arguments = string.Format("\"{0}\"", dir);
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                    }
                }
            }
            catch
            {
                // Best-effort shell launch
            }
        }

        public static void OpenInSystemViewer(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = filePath;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
                // Best-effort default app launch
            }
        }

        public static void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = url;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
                // Best-effort browser launch
            }
        }

        public static string PickFolder(Window owner, string initialFolder)
        {
            return PickFolder(owner, initialFolder, "Choose a Photo Folder", false);
        }

        public static string PickFolder(Window owner, string initialFolder, string title, bool allowNewFolder)
        {
            IntPtr hwnd = owner != null ? new WindowInteropHelper(owner).Handle : IntPtr.Zero;
            string picked = TryPickWithVistaDialog(hwnd, initialFolder, title);
            if (picked != null)
            {
                return picked.Length == 0 ? null : picked;
            }

            return PickWithLegacyFallback(initialFolder, title, allowNewFolder);
        }

        // Returns: folder path on OK, "" on Cancel, null if COM dialog failed to initialize.
        private static string TryPickWithVistaDialog(IntPtr hwnd, string initialFolder, string title)
        {
            IModalFolderDialog dialog = null;
            IShellFolderItem initialItem = null;
            IShellFolderItem resultItem = null;

            try
            {
                Type dialogType = Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7"));
                if (dialogType == null)
                {
                    return null;
                }

                dialog = (IModalFolderDialog)Activator.CreateInstance(dialogType);

                uint options;
                dialog.GetOptions(out options);
                // PickFolders (0x20) | ForceFileSystem (0x40) | PathMustExist (0x800)
                options |= 0x00000020u | 0x00000040u | 0x00000800u;
                dialog.SetOptions(options);
                dialog.SetTitle(string.IsNullOrEmpty(title) ? "Choose a Folder" : title);

                string startDir = ResolveInitialDirectory(initialFolder);
                if (!string.IsNullOrEmpty(startDir) && Directory.Exists(startDir))
                {
                    Guid shellItemGuid = typeof(IShellFolderItem).GUID;
                    object obj;
                    if (SHCreateItemFromParsingName(startDir, IntPtr.Zero, ref shellItemGuid, out obj) == 0 && obj != null)
                    {
                        initialItem = (IShellFolderItem)obj;
                        dialog.SetFolder(initialItem);
                    }
                }

                int hr = dialog.Show(hwnd);
                if (hr == unchecked((int)0x800704C7)) // ERROR_CANCELLED
                {
                    return string.Empty;
                }
                if (hr != 0)
                {
                    return null;
                }

                dialog.GetResult(out resultItem);
                if (resultItem == null)
                {
                    return string.Empty;
                }

                IntPtr ptr = IntPtr.Zero;
                try
                {
                    resultItem.GetDisplayName(0x80058000u, out ptr); // SIGDN_FILESYSPATH
                    return ptr != IntPtr.Zero ? Marshal.PtrToStringUni(ptr) : string.Empty;
                }
                finally
                {
                    if (ptr != IntPtr.Zero)
                    {
                        Marshal.FreeCoTaskMem(ptr);
                    }
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                if (resultItem != null) Marshal.ReleaseComObject(resultItem);
                if (initialItem != null) Marshal.ReleaseComObject(initialItem);
                if (dialog != null) Marshal.ReleaseComObject(dialog);
            }
        }

        private static string PickWithLegacyFallback(string initialFolder, string title, bool allowNewFolder)
        {
            using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = string.IsNullOrEmpty(title) ? "Choose a folder" : title;
                dlg.ShowNewFolderButton = allowNewFolder;
                string startDir = ResolveInitialDirectory(initialFolder);
                if (!string.IsNullOrEmpty(startDir) && Directory.Exists(startDir))
                {
                    dlg.SelectedPath = startDir;
                }

                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    return dlg.SelectedPath;
                }
                return null;
            }
        }

        private static string ResolveInitialDirectory(string lastFolder)
        {
            if (!string.IsNullOrEmpty(lastFolder))
            {
                try
                {
                    string parent = Path.GetDirectoryName(lastFolder.TrimEnd('\\', '/'));
                    if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                    {
                        return parent;
                    }
                    if (Directory.Exists(lastFolder))
                    {
                        return lastFolder;
                    }
                }
                catch
                {
                    // Fall through to Pictures folder
                }
            }

            string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            return Directory.Exists(pics) ? pics : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        /// <summary>
        /// Safely moves each file to the Windows Recycle Bin. Never performs permanent deletion.
        /// </summary>
        public static RecycleResult MoveFilesToRecycleBin(IList<string> filePaths, Action<int, int> onProgress)
        {
            RecycleResult result = new RecycleResult();
            int total = filePaths.Count;

            for (int i = 0; i < total; i++)
            {
                string path = filePaths[i];
                try
                {
                    if (File.Exists(path))
                    {
                        FileSystem.DeleteFile(
                            path,
                            UIOption.OnlyErrorDialogs,
                            RecycleOption.SendToRecycleBin,
                            UICancelOption.ThrowException);
                        result.MovedCount++;
                    }
                }
                catch
                {
                    result.FailedFiles.Add(Path.GetFileName(path));
                }

                if (onProgress != null)
                {
                    onProgress(i + 1, total);
                }
            }

            return result;
        }

        /// <summary>
        /// Safely moves each kept photo to its chosen destination folder.
        /// Never replaces an existing file (adds a numbered suffix instead) and skips missing destination folders.
        /// </summary>
        public static MoveBatchResult MoveFilesToFolders(IList<MoveRequest> requests, Action<int, int> onProgress)
        {
            MoveBatchResult result = new MoveBatchResult();
            int total = requests != null ? requests.Count : 0;

            for (int i = 0; i < total; i++)
            {
                MoveRequest req = requests[i];
                if (req == null || string.IsNullOrEmpty(req.SourcePath) || string.IsNullOrEmpty(req.DestinationFolder))
                {
                    if (onProgress != null) onProgress(i + 1, total);
                    continue;
                }

                string src = req.SourcePath;
                string destDir = req.DestinationFolder.TrimEnd('\\', '/');

                try
                {
                    if (!Directory.Exists(destDir))
                    {
                        int prev;
                        result.MissingFolders.TryGetValue(destDir, out prev);
                        result.MissingFolders[destDir] = prev + 1;
                    }
                    else if (!File.Exists(src))
                    {
                        result.FailedFiles.Add(Path.GetFileName(src));
                    }
                    else
                    {
                        string srcDir = (Path.GetDirectoryName(src) ?? string.Empty).TrimEnd('\\', '/');
                        if (string.Equals(srcDir, destDir, StringComparison.OrdinalIgnoreCase))
                        {
                            result.AlreadyInFolderCount++;
                        }
                        else if (TrySafeMoveFile(src, destDir))
                        {
                            result.MovedCount++;
                        }
                        else
                        {
                            result.FailedFiles.Add(Path.GetFileName(src));
                        }
                    }
                }
                catch
                {
                    result.FailedFiles.Add(Path.GetFileName(src));
                }

                if (onProgress != null)
                {
                    onProgress(i + 1, total);
                }
            }

            return result;
        }

        private static bool TrySafeMoveFile(string sourcePath, string destDir)
        {
            string fileName = Path.GetFileName(sourcePath);
            string baseName = Path.GetFileNameWithoutExtension(sourcePath);
            string ext = Path.GetExtension(sourcePath);

            int suffix = 0;
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                string candidateName = suffix == 0
                    ? fileName
                    : string.Format("{0} ({1}){2}", baseName, suffix, ext);
                string destPath = Path.Combine(destDir, candidateName);

                if (File.Exists(destPath) || Directory.Exists(destPath))
                {
                    suffix++;
                    continue;
                }

                bool moved = MoveFileExW(sourcePath, destPath, MOVEFILE_COPY_ALLOWED | MOVEFILE_WRITE_THROUGH);
                if (moved)
                {
                    return true;
                }

                int err = Marshal.GetLastWin32Error();
                if (err == ERROR_FILE_EXISTS || err == ERROR_ALREADY_EXISTS)
                {
                    suffix++;
                    continue;
                }

                return false;
            }

            return false;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string path,
            IntPtr pbc,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out object ppv);

        [ComImport]
        [Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IModalFolderDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void Slot01();
            void Slot02();
            void Slot03();
            void Slot04();
            void Slot05();
            void SetOptions(uint fos);
            void GetOptions(out uint fos);
            void Slot08();
            void SetFolder(IShellFolderItem psi);
            void Slot10();
            void Slot11();
            void Slot12();
            void Slot13();
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void Slot15();
            void Slot16();
            void GetResult(out IShellFolderItem ppsi);
        }

        [ComImport]
        [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellFolderItem
        {
            void Slot01();
            void Slot02();
            void GetDisplayName(uint sigdnName, out IntPtr ppszName);
        }
    }
}
