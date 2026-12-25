using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BinItOrKeepIt
{
    internal sealed class PhotoLoader
    {
        private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp", ".heic", ".bmp", ".mpo"
        };

        private static readonly HashSet<string> VideoExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mov", ".avi", ".mkv", ".wmv", ".m4v", ".3gp", ".webm", ".mts", ".m2ts", ".mpg", ".mpeg"
        };

        private static readonly CultureInfo UkCulture = CultureInfo.GetCultureInfo("en-GB");

        private const int MaxDisplayEdge = 2400;
        private const int MaxFallbackEdge = 1920;
        private const int MaxCacheEntries = 6;

        private readonly ConcurrentDictionary<string, Task<LoadedPhoto>> _cache =
            new ConcurrentDictionary<string, Task<LoadedPhoto>>(StringComparer.OrdinalIgnoreCase);

        private readonly Queue<string> _cacheOrder = new Queue<string>();
        private readonly object _orderLock = new object();

        public static FolderScanResult ScanFolder(string folderPath, bool includeSubfolders)
        {
            FolderScanResult result = new FolderScanResult();
            result.FolderPath = folderPath;
            result.IncludeSubfolders = includeSubfolders;

            string trimmed = folderPath.TrimEnd('\\', '/');
            result.FolderName = Path.GetFileName(trimmed);
            if (string.IsNullOrEmpty(result.FolderName))
            {
                result.FolderName = folderPath;
            }

            List<string> photos = new List<string>();
            int videos = 0;

            CollectFiles(folderPath, includeSubfolders, photos, ref videos);

            photos.Sort(NativeShell.CompareNatural);
            result.PhotoPaths = photos;
            result.VideoCount = videos;
            return result;
        }

        private static void CollectFiles(string dir, bool recursive, List<string> photos, ref int videos)
        {
            string[] files;
            try
            {
                files = Directory.GetFiles(dir);
            }
            catch
            {
                return;
            }

            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                string ext = Path.GetExtension(file);
                if (string.IsNullOrEmpty(ext)) continue;

                if (ImageExtensions.Contains(ext))
                {
                    photos.Add(file);
                }
                else if (VideoExtensions.Contains(ext))
                {
                    videos++;
                }
            }

            if (!recursive) return;

            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(dir);
            }
            catch
            {
                return;
            }

            for (int i = 0; i < subDirs.Length; i++)
            {
                CollectFiles(subDirs[i], true, photos, ref videos);
            }
        }

        public void ClearCache()
        {
            _cache.Clear();
            lock (_orderLock)
            {
                _cacheOrder.Clear();
            }
        }

        public Task<LoadedPhoto> GetPhotoAsync(string filePath)
        {
            Task<LoadedPhoto> existing;
            if (_cache.TryGetValue(filePath, out existing))
            {
                return existing;
            }

            Task<LoadedPhoto> task = Task.Run(() => LoadPhotoInternal(filePath));
            if (_cache.TryAdd(filePath, task))
            {
                TrackCacheEntry(filePath);
            }
            else
            {
                Task<LoadedPhoto> raced;
                if (_cache.TryGetValue(filePath, out raced))
                {
                    return raced;
                }
            }

            return task;
        }

        public void PreloadAround(IList<string> allPaths, int currentIndex)
        {
            if (allPaths == null || allPaths.Count == 0) return;

            int[] offsets = new int[] { 1, 2, -1 };
            for (int i = 0; i < offsets.Length; i++)
            {
                int idx = currentIndex + offsets[i];
                if (idx >= 0 && idx < allPaths.Count)
                {
                    string path = allPaths[idx];
                    if (!_cache.ContainsKey(path))
                    {
                        GetPhotoAsync(path);
                    }
                }
            }
        }

        private void TrackCacheEntry(string key)
        {
            lock (_orderLock)
            {
                _cacheOrder.Enqueue(key);
                while (_cacheOrder.Count > MaxCacheEntries)
                {
                    string oldest = _cacheOrder.Dequeue();
                    Task<LoadedPhoto> removed;
                    _cache.TryRemove(oldest, out removed);
                }
            }
        }

        public static BitmapSource LoadThumbnail(string filePath, int targetWidth)
        {
            try
            {
                byte[] data = File.ReadAllBytes(filePath);
                if (data == null || data.Length == 0) return null;

                bool isMpo = IsMpoExtension(filePath);

                // Fast path for normal images
                if (!isMpo)
                {
                    BitmapSource fast = TryDecodeWic(data, targetWidth, true);
                    if (fast != null) return fast;
                }

                // Fallback pipeline for MPO / non-standard / damaged files
                string badge;
                DateTime? fallbackDate;
                return TryFallbackDecode(filePath, data, targetWidth, out badge, out fallbackDate);
            }
            catch
            {
                return null;
            }
        }

        private static LoadedPhoto LoadPhotoInternal(string filePath)
        {
            LoadedPhoto result = new LoadedPhoto();
            result.FilePath = filePath;
            result.DateCaption = FallbackFileDate(filePath);

            byte[] fileBytes = null;
            try
            {
                FileInfo fi = new FileInfo(filePath);
                if (fi.Exists)
                {
                    result.FileSizeBytes = fi.Length;
                }

                fileBytes = File.ReadAllBytes(filePath);
                result.FileSizeBytes = fileBytes.Length;
                result.DetectedType = DetectMimeType(filePath, fileBytes);

                if (fileBytes.Length == 0)
                {
                    result.IsCorrupted = true;
                    result.ErrorMessage = "Empty file (0 bytes)";
                    return result;
                }

                bool isMpoExt = IsMpoExtension(filePath);

                // Fast path: standard WIC decode for normal images (zero overhead)
                if (!isMpoExt)
                {
                    DateTime? exifDate;
                    BitmapSource fastImg = TryDecodeWicFull(fileBytes, MaxDisplayEdge, out exifDate);
                    if (fastImg != null)
                    {
                        if (exifDate.HasValue)
                        {
                            result.DateCaption = FormatDate(exifDate.Value);
                        }
                        result.Image = fastImg;
                        result.IsCorrupted = false;
                        return result;
                    }
                }

                // Fallback pipeline (only runs for .mpo or when native WIC fails)
                string badge;
                DateTime? fallbackDate;
                BitmapSource fallbackImg = TryFallbackDecode(filePath, fileBytes, MaxFallbackEdge, out badge, out fallbackDate);
                if (fallbackImg != null)
                {
                    if (fallbackDate.HasValue)
                    {
                        result.DateCaption = FormatDate(fallbackDate.Value);
                    }
                    result.Image = fallbackImg;
                    result.PreviewBadge = badge;
                    result.IsCorrupted = false;
                    return result;
                }

                result.IsCorrupted = true;
                result.ErrorMessage = "Could not decode image data";
            }
            catch (Exception ex)
            {
                result.IsCorrupted = true;
                result.ErrorMessage = ex.Message;
                if (string.IsNullOrEmpty(result.DetectedType))
                {
                    result.DetectedType = DetectMimeType(filePath, fileBytes);
                }
            }

            return result;
        }

        private static BitmapSource TryDecodeWicFull(byte[] fileBytes, int maxEdge, out DateTime? exifDate)
        {
            exifDate = null;
            try
            {
                int orientation = 1;
                int rawWidth = 0;
                int rawHeight = 0;

                using (MemoryStream metaStream = new MemoryStream(fileBytes))
                {
                    BitmapDecoder decoder = CreateDecoderSafe(metaStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (decoder == null || decoder.Frames.Count == 0)
                    {
                        return null;
                    }

                    BitmapFrame frame = decoder.Frames[0];
                    rawWidth = frame.PixelWidth;
                    rawHeight = frame.PixelHeight;
                    if (rawWidth <= 0 || rawHeight <= 0) return null;

                    BitmapMetadata md = frame.Metadata as BitmapMetadata;
                    if (md != null)
                    {
                        orientation = ReadExifOrientation(md);
                        exifDate = ReadDateTaken(md);
                    }
                }

                BitmapSource decoded;
                using (MemoryStream imgStream = new MemoryStream(fileBytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;

                    if (maxEdge > 0 && (rawWidth > maxEdge || rawHeight > maxEdge))
                    {
                        if (rawWidth >= rawHeight)
                        {
                            bmp.DecodePixelWidth = maxEdge;
                        }
                        else
                        {
                            bmp.DecodePixelHeight = maxEdge;
                        }
                    }

                    bmp.StreamSource = imgStream;
                    bmp.EndInit();
                    bmp.Freeze();
                    decoded = bmp;
                }

                BitmapSource oriented = ApplyExifOrientation(decoded, orientation);
                if (oriented.CanFreeze && !oriented.IsFrozen)
                {
                    oriented.Freeze();
                }
                return oriented;
            }
            catch
            {
                return null;
            }
        }

        private static BitmapSource TryDecodeWic(byte[] data, int targetWidth, bool isThumbnail)
        {
            try
            {
                int orientation = 1;
                using (MemoryStream msMeta = new MemoryStream(data))
                {
                    BitmapDecoder metaDecoder = CreateDecoderSafe(msMeta, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (metaDecoder == null || metaDecoder.Frames.Count == 0) return null;
                    BitmapMetadata md = metaDecoder.Frames[0].Metadata as BitmapMetadata;
                    orientation = ReadExifOrientation(md);
                }

                BitmapSource source;
                using (MemoryStream msImg = new MemoryStream(data))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    if (isThumbnail && targetWidth > 0)
                    {
                        bmp.DecodePixelWidth = targetWidth;
                    }
                    bmp.StreamSource = msImg;
                    bmp.EndInit();
                    bmp.Freeze();
                    source = bmp;
                }

                source = ApplyExifOrientation(source, orientation);
                if (source.CanFreeze && !source.IsFrozen)
                {
                    source.Freeze();
                }
                return source;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Multi-tier fallback decoder for .mpo files, misnamed formats, CMYK/non-standard JPEGs,
        /// corrupted APPn/ICC segments, truncated JPEGs, and embedded EXIF thumbnails.
        /// </summary>
        private static BitmapSource TryFallbackDecode(
            string filePath,
            byte[] rawBytes,
            int maxEdge,
            out string previewBadge,
            out DateTime? extractedDate)
        {
            previewBadge = null;
            extractedDate = null;

            if (rawBytes == null || rawBytes.Length < 4) return null;

            bool isMpo = IsMpoExtension(filePath) || HasMpoSignature(rawBytes);

            // Extract metadata safely from GDI+ or raw EXIF before any header stripping
            int exifOrientation = 1;
            TryReadGdiMetadata(rawBytes, out exifOrientation, out extractedDate);

            // Tier 1: MPO / Multi-JPEG primary frame 0 extraction (FF D8 ... FF D9)
            if (isMpo || LooksLikeJpeg(rawBytes))
            {
                bool hasMultipleFrames;
                byte[] frame0 = ExtractPrimaryJpegFrame(rawBytes, out hasMultipleFrames);
                if (hasMultipleFrames)
                {
                    isMpo = true;
                }

                if (frame0 != null && frame0.Length > 32)
                {
                    DateTime? wicDate;
                    BitmapSource wicFrame = TryDecodeWicFull(frame0, maxEdge, out wicDate);
                    if (wicFrame != null)
                    {
                        if (wicDate.HasValue) extractedDate = wicDate;
                        if (isMpo) previewBadge = "MPO Preview (Frame 1)";
                        return wicFrame;
                    }

                    BitmapSource gdiFrame = TryDecodeViaGdiPlus(frame0, maxEdge, exifOrientation);
                    if (gdiFrame != null)
                    {
                        if (isMpo) previewBadge = "MPO Preview (Frame 1)";
                        return gdiFrame;
                    }
                }
            }

            // Tier 2: Direct GDI+ forgiving decode (handles CMYK JPEGs, misnamed GIF/TIFF/BMP, quirky 2012 phone JPEGs)
            BitmapSource gdiDirect = TryDecodeViaGdiPlus(rawBytes, maxEdge, exifOrientation);
            if (gdiDirect != null)
            {
                if (isMpo) previewBadge = "MPO Preview (Frame 1)";
                return gdiDirect;
            }

            // Tier 3: Strip corrupt APPn / ICC / COM headers from JPEG and retry WIC + GDI+
            if (LooksLikeJpeg(rawBytes))
            {
                byte[] sanitized = StripNonEssentialJpegSegments(rawBytes);
                if (sanitized != null && sanitized.Length > 32)
                {
                    DateTime? unusedDate;
                    BitmapSource wicClean = TryDecodeWicFull(sanitized, maxEdge, out unusedDate);
                    if (wicClean != null)
                    {
                        wicClean = ApplyExifOrientation(wicClean, exifOrientation);
                        if (isMpo) previewBadge = "MPO Preview (Frame 1)";
                        return wicClean;
                    }

                    BitmapSource gdiClean = TryDecodeViaGdiPlus(sanitized, maxEdge, exifOrientation);
                    if (gdiClean != null)
                    {
                        if (isMpo) previewBadge = "MPO Preview (Frame 1)";
                        return gdiClean;
                    }
                }
            }

            // Tier 4: Embedded EXIF thumbnail extraction (APP1 embedded JPEG)
            byte[] exifThumb = ExtractEmbeddedExifThumbnail(rawBytes);
            if (exifThumb != null && exifThumb.Length > 32)
            {
                DateTime? unusedDate;
                BitmapSource thumbImg = TryDecodeWicFull(exifThumb, maxEdge, out unusedDate);
                if (thumbImg == null)
                {
                    thumbImg = TryDecodeViaGdiPlus(exifThumb, maxEdge, exifOrientation);
                }
                else
                {
                    thumbImg = ApplyExifOrientation(thumbImg, exifOrientation);
                }

                if (thumbImg != null)
                {
                    previewBadge = "Low-res preview (file may be damaged)";
                    return thumbImg;
                }
            }

            return null;
        }

        private static BitmapSource TryDecodeViaGdiPlus(byte[] bytes, int maxEdge, int fallbackOrientation)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                using (System.Drawing.Image src = System.Drawing.Image.FromStream(ms, false, false))
                {
                    int w = src.Width;
                    int h = src.Height;
                    if (w <= 0 || h <= 0) return null;

                    int orientation = ReadGdiOrientation(src);
                    if (orientation <= 1 && fallbackOrientation > 1)
                    {
                        orientation = fallbackOrientation;
                    }

                    int targetW = w;
                    int targetH = h;
                    if (maxEdge > 0 && (w > maxEdge || h > maxEdge))
                    {
                        double scale = Math.Min((double)maxEdge / w, (double)maxEdge / h);
                        targetW = Math.Max(1, (int)Math.Round(w * scale));
                        targetH = Math.Max(1, (int)Math.Round(h * scale));
                    }

                    // Render onto clean sRGB bitmap (fixes CMYK, indexed palettes, non-standard pixel formats)
                    using (System.Drawing.Bitmap srgb = new System.Drawing.Bitmap(targetW, targetH, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                    {
                        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(srgb))
                        {
                            g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                            g.DrawImage(src, 0, 0, targetW, targetH);
                        }

                        // Re-encode clean sRGB bitmap to PNG/BMP in memory for reliable WPF BitmapSource conversion
                        using (MemoryStream outMs = new MemoryStream())
                        {
                            srgb.Save(outMs, System.Drawing.Imaging.ImageFormat.Png);
                            outMs.Position = 0;

                            BitmapImage wpfBmp = new BitmapImage();
                            wpfBmp.BeginInit();
                            wpfBmp.CacheOption = BitmapCacheOption.OnLoad;
                            wpfBmp.StreamSource = outMs;
                            wpfBmp.EndInit();
                            wpfBmp.Freeze();

                            BitmapSource oriented = ApplyExifOrientation(wpfBmp, orientation);
                            if (oriented.CanFreeze && !oriented.IsFrozen)
                            {
                                oriented.Freeze();
                            }
                            return oriented;
                        }
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static void TryReadGdiMetadata(byte[] bytes, out int orientation, out DateTime? dateTaken)
        {
            orientation = 1;
            dateTaken = null;
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                using (System.Drawing.Image img = System.Drawing.Image.FromStream(ms, false, false))
                {
                    orientation = ReadGdiOrientation(img);
                    dateTaken = ReadGdiDateTaken(img);
                }
            }
            catch
            {
                // Ignore
            }
        }

        private static int ReadGdiOrientation(System.Drawing.Image img)
        {
            try
            {
                const int OrientationTag = 0x0112;
                int[] ids = img.PropertyIdList;
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i] == OrientationTag)
                    {
                        System.Drawing.Imaging.PropertyItem prop = img.GetPropertyItem(OrientationTag);
                        if (prop != null && prop.Value != null && prop.Value.Length >= 2)
                        {
                            int val = BitConverter.ToUInt16(prop.Value, 0);
                            if (val >= 1 && val <= 8) return val;
                        }
                        break;
                    }
                }
            }
            catch
            {
                // Ignore
            }
            return 1;
        }

        private static DateTime? ReadGdiDateTaken(System.Drawing.Image img)
        {
            try
            {
                int[] dateTags = new int[] { 0x9003, 0x9004, 0x0132 };
                HashSet<int> present = new HashSet<int>(img.PropertyIdList);

                for (int i = 0; i < dateTags.Length; i++)
                {
                    if (!present.Contains(dateTags[i])) continue;
                    System.Drawing.Imaging.PropertyItem prop = img.GetPropertyItem(dateTags[i]);
                    if (prop != null && prop.Value != null && prop.Value.Length > 0)
                    {
                        string text = Encoding.ASCII.GetString(prop.Value);
                        DateTime? parsed = ParseExifDateString(text);
                        if (parsed.HasValue) return parsed.Value;
                    }
                }
            }
            catch
            {
                // Ignore
            }
            return null;
        }

        /// <summary>
        /// Walks JPEG segments accurately to extract primary Frame 0 (skipping APPn EXIF thumbnails)
        /// and appends EOI (FF D9) if the stream is truncated.
        /// </summary>
        private static byte[] ExtractPrimaryJpegFrame(byte[] data, out bool hasAdditionalFrames)
        {
            hasAdditionalFrames = false;
            int soi = FindJpegSoi(data, 0);
            if (soi < 0) return null;

            int pos = soi + 2;
            int len = data.Length;

            while (pos + 1 < len)
            {
                if (data[pos] != 0xFF)
                {
                    pos++;
                    continue;
                }

                // Skip fill 0xFF bytes
                while (pos < len && data[pos] == 0xFF) pos++;
                if (pos >= len) break;

                byte marker = data[pos++];

                // Standalone markers without length
                if (marker == 0x00 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8))
                {
                    continue;
                }

                if (marker == 0xD9) // EOI
                {
                    int end = pos;
                    hasAdditionalFrames = FindJpegSoi(data, end) >= 0;
                    byte[] frame = new byte[end - soi];
                    Buffer.BlockCopy(data, soi, frame, 0, frame.Length);
                    return frame;
                }

                if (pos + 2 > len) break;
                int segLen = (data[pos] << 8) | data[pos + 1];
                if (segLen < 2) break;

                if (marker == 0xDA) // Start of Scan: skip header, then scan entropy data for EOI
                {
                    pos += segLen;
                    while (pos + 1 < len)
                    {
                        if (data[pos] == 0xFF)
                        {
                            byte next = data[pos + 1];
                            if (next == 0x00 || (next >= 0xD0 && next <= 0xD7) || next == 0xFF)
                            {
                                pos += (next == 0xFF) ? 1 : 2;
                                continue;
                            }
                            if (next == 0xD9) // Found true EOI!
                            {
                                int end = pos + 2;
                                hasAdditionalFrames = FindJpegSoi(data, end) >= 0;
                                byte[] frame = new byte[end - soi];
                                Buffer.BlockCopy(data, soi, frame, 0, frame.Length);
                                return frame;
                            }
                            // Another marker (e.g., progressive JPEG next DHT/SOS): break back to marker loop
                            break;
                        }
                        pos++;
                    }
                    continue;
                }

                // Skip length-prefixed segment (including APP1 EXIF containing thumbnails!)
                pos += segLen;
            }

            // Truncated JPEG without trailing FF D9: slice from SOI to EOF and append FF D9
            int remaining = len - soi;
            if (remaining > 32)
            {
                byte[] patched = new byte[remaining + 2];
                Buffer.BlockCopy(data, soi, patched, 0, remaining);
                patched[remaining] = 0xFF;
                patched[remaining + 1] = 0xD9;
                return patched;
            }

            return null;
        }

        /// <summary>
        /// Strips APP0..APP15 and COM segments (which often hold corrupt ICC profiles or broken EXIF/XMP)
        /// while keeping SOI, DQT, DHT, DRI, SOF, SOS, and scan data intact.
        /// </summary>
        private static byte[] StripNonEssentialJpegSegments(byte[] data)
        {
            int soi = FindJpegSoi(data, 0);
            if (soi < 0) return null;

            using (MemoryStream ms = new MemoryStream(data.Length))
            {
                ms.WriteByte(0xFF);
                ms.WriteByte(0xD8);

                int pos = soi + 2;
                int len = data.Length;
                bool wroteSos = false;

                while (pos + 1 < len)
                {
                    if (data[pos] != 0xFF)
                    {
                        pos++;
                        continue;
                    }

                    while (pos < len && data[pos] == 0xFF) pos++;
                    if (pos >= len) break;

                    byte marker = data[pos++];

                    if (marker == 0xD9)
                    {
                        ms.WriteByte(0xFF);
                        ms.WriteByte(0xD9);
                        break;
                    }

                    if (marker == 0x00 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8))
                    {
                        continue;
                    }

                    if (pos + 2 > len) break;
                    int segLen = (data[pos] << 8) | data[pos + 1];
                    if (segLen < 2 || pos + segLen > len) break;

                    // Drop APP0..APP15 (0xE0..0xEF) and COM (0xFE)
                    bool drop = (marker >= 0xE0 && marker <= 0xEF) || marker == 0xFE;

                    if (marker == 0xDA) // SOS + scan data
                    {
                        wroteSos = true;
                        ms.WriteByte(0xFF);
                        ms.WriteByte(marker);
                        ms.Write(data, pos, segLen);
                        pos += segLen;

                        int scanStart = pos;
                        while (pos + 1 < len)
                        {
                            if (data[pos] == 0xFF)
                            {
                                byte next = data[pos + 1];
                                if (next == 0x00 || (next >= 0xD0 && next <= 0xD7) || next == 0xFF)
                                {
                                    pos += (next == 0xFF) ? 1 : 2;
                                    continue;
                                }
                                break;
                            }
                            pos++;
                        }
                        int scanEnd = (pos + 1 >= len) ? len : pos;
                        if (scanEnd > scanStart)
                        {
                            ms.Write(data, scanStart, scanEnd - scanStart);
                        }
                        continue;
                    }

                    if (!drop)
                    {
                        ms.WriteByte(0xFF);
                        ms.WriteByte(marker);
                        ms.Write(data, pos, segLen);
                    }

                    pos += segLen;
                }

                if (!wroteSos) return null;

                byte[] output = ms.ToArray();
                if (output.Length < 4 || output[output.Length - 2] != 0xFF || output[output.Length - 1] != 0xD9)
                {
                    ms.WriteByte(0xFF);
                    ms.WriteByte(0xD9);
                    output = ms.ToArray();
                }

                return output;
            }
        }

        /// <summary>
        /// Looks inside APP1 (EXIF) segments for an embedded JPEG thumbnail (FF D8 FF ... FF D9).
        /// </summary>
        private static byte[] ExtractEmbeddedExifThumbnail(byte[] data)
        {
            if (!LooksLikeJpeg(data)) return null;

            int pos = 2;
            int len = Math.Min(data.Length, 256 * 1024); // EXIF headers live near start of file

            while (pos + 4 < len)
            {
                if (data[pos] != 0xFF) { pos++; continue; }
                while (pos < len && data[pos] == 0xFF) pos++;
                if (pos >= len) break;

                byte marker = data[pos++];
                if (marker == 0xDA || marker == 0xD9) break;
                if (pos + 2 > len) break;

                int segLen = (data[pos] << 8) | data[pos + 1];
                if (segLen < 2 || pos + segLen > data.Length) break;

                if (marker == 0xE1) // APP1 (EXIF)
                {
                    int segStart = pos + 2;
                    int segEnd = pos + segLen;
                    int thumbSoi = FindJpegSoi(data, segStart, segEnd);
                    if (thumbSoi >= segStart)
                    {
                        // Find EOI within the APP1 segment
                        for (int j = segEnd - 2; j > thumbSoi + 4; j--)
                        {
                            if (data[j] == 0xFF && data[j + 1] == 0xD9)
                            {
                                int thumbLen = (j + 2) - thumbSoi;
                                if (thumbLen > 128)
                                {
                                    byte[] thumb = new byte[thumbLen];
                                    Buffer.BlockCopy(data, thumbSoi, thumb, 0, thumbLen);
                                    return thumb;
                                }
                            }
                        }
                    }
                }

                pos += segLen;
            }

            return null;
        }

        private static bool IsMpoExtension(string filePath)
        {
            return string.Equals(Path.GetExtension(filePath), ".mpo", StringComparison.OrdinalIgnoreCase);
        }

        private static bool LooksLikeJpeg(byte[] data)
        {
            return data != null && data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;
        }

        private static bool HasMpoSignature(byte[] data)
        {
            if (!LooksLikeJpeg(data)) return false;
            int scanLimit = Math.Min(data.Length - 4, 65536);
            for (int i = 2; i < scanLimit; i++)
            {
                // APP2 MPF\0 marker: 4D 50 46 00
                if (data[i] == 0x4D && data[i + 1] == 0x50 && data[i + 2] == 0x46 && data[i + 3] == 0x00)
                {
                    return true;
                }
            }
            return false;
        }

        private static int FindJpegSoi(byte[] data, int startIndex)
        {
            return FindJpegSoi(data, startIndex, data.Length);
        }

        private static int FindJpegSoi(byte[] data, int startIndex, int endExclusive)
        {
            int limit = Math.Min(endExclusive, data.Length) - 3;
            for (int i = startIndex; i <= limit; i++)
            {
                if (data[i] == 0xFF && data[i + 1] == 0xD8 && data[i + 2] == 0xFF)
                {
                    return i;
                }
            }
            return -1;
        }

        public static string DetectMimeType(string filePath, byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return "Empty file (0 bytes)";
            }

            if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            {
                if (IsMpoExtension(filePath) || HasMpoSignature(data))
                {
                    return "image/mpo (Multi-Picture Object)";
                }
                return "image/jpeg (non-standard or damaged)";
            }

            if (data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47)
            {
                return "image/png";
            }

            if (data.Length >= 6 && data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x38)
            {
                return "image/gif";
            }

            if (data.Length >= 12 && data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46
                && data[8] == 0x57 && data[9] == 0x45 && data[10] == 0x42 && data[11] == 0x50)
            {
                return "image/webp";
            }

            if (data.Length >= 2 && data[0] == 0x42 && data[1] == 0x4D)
            {
                return "image/bmp";
            }

            if (data.Length >= 4 && ((data[0] == 0x49 && data[1] == 0x49 && data[2] == 0x2A && data[3] == 0x00)
                || (data[0] == 0x4D && data[1] == 0x4D && data[2] == 0x00 && data[3] == 0x2A)))
            {
                return "image/tiff";
            }

            if (data.Length >= 12 && data[4] == 0x66 && data[5] == 0x74 && data[6] == 0x79 && data[7] == 0x70)
            {
                string brand = Encoding.ASCII.GetString(data, 8, 4).ToLowerInvariant();
                if (brand == "heic" || brand == "heix" || brand == "mif1" || brand == "msf1" || brand == "hevc")
                {
                    return "image/heic (HEIF)";
                }
                if (brand == "avif" || brand == "avis")
                {
                    return "image/avif";
                }
                return string.Format("video/mp4 ({0} container masquerading as image)", brand.Trim());
            }

            if (data.Length >= 4 && data[0] == 0x25 && data[1] == 0x50 && data[2] == 0x44 && data[3] == 0x46)
            {
                return "application/pdf";
            }

            if (data.Length >= 4 && data[0] == 0x50 && data[1] == 0x4B && data[2] == 0x03 && data[3] == 0x04)
            {
                return "application/zip";
            }

            int hexLen = Math.Min(4, data.Length);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < hexLen; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(data[i].ToString("X2"));
            }
            return string.Format("application/octet-stream (header: {0})", sb.ToString());
        }

        public static string FormatFileSize(long bytes)
        {
            if (bytes <= 0) return "0 KB (empty file)";
            if (bytes < 1024) return string.Format("{0} B", bytes);
            if (bytes < 1024 * 1024) return string.Format("{0:0.#} KB", bytes / 1024.0);
            return string.Format("{0:0.##} MB", bytes / (1024.0 * 1024.0));
        }

        private static BitmapDecoder CreateDecoderSafe(Stream stream, BitmapCreateOptions createOptions, BitmapCacheOption cacheOption)
        {
            try
            {
                return BitmapDecoder.Create(stream, createOptions, cacheOption);
            }
            catch
            {
                try
                {
                    stream.Position = 0;
                    return BitmapDecoder.Create(stream, createOptions | BitmapCreateOptions.IgnoreColorProfile, cacheOption);
                }
                catch
                {
                    return null;
                }
            }
        }

        private static int ReadExifOrientation(BitmapMetadata md)
        {
            if (md == null) return 1;

            string[] queries = new string[]
            {
                "/app1/ifd/{ushort=274}",
                "/ifd/{ushort=274}",
                "System.Photo.Orientation"
            };

            for (int i = 0; i < queries.Length; i++)
            {
                try
                {
                    if (md.ContainsQuery(queries[i]))
                    {
                        object val = md.GetQuery(queries[i]);
                        if (val != null)
                        {
                            int parsed = Convert.ToInt32(val, CultureInfo.InvariantCulture);
                            if (parsed >= 1 && parsed <= 8)
                            {
                                return parsed;
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore malformed metadata query
                }
            }

            return 1;
        }

        private static DateTime? ReadDateTaken(BitmapMetadata md)
        {
            if (md == null) return null;

            string[] exifQueries = new string[]
            {
                "/app1/ifd/exif/{ushort=36867}",
                "/ifd/exif/{ushort=36867}",
                "/app1/ifd/exif/{ushort=36868}",
                "/ifd/exif/{ushort=36868}",
                "/app1/ifd/{ushort=306}"
            };

            for (int i = 0; i < exifQueries.Length; i++)
            {
                try
                {
                    if (md.ContainsQuery(exifQueries[i]))
                    {
                        object raw = md.GetQuery(exifQueries[i]);
                        DateTime? parsed = ParseExifDateString(raw as string);
                        if (parsed.HasValue)
                        {
                            return parsed.Value;
                        }
                    }
                }
                catch
                {
                    // Ignore query errors
                }
            }

            try
            {
                string taken = md.DateTaken;
                if (!string.IsNullOrEmpty(taken))
                {
                    DateTime dt;
                    if (DateTime.TryParse(taken, CultureInfo.CurrentCulture, DateTimeStyles.None, out dt) ||
                        DateTime.TryParse(taken, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                    {
                        if (dt.Year >= 1970 && dt.Year <= 2100)
                        {
                            return dt;
                        }
                    }
                }
            }
            catch
            {
                // Ignore unsupported metadata property
            }

            return null;
        }

        private static DateTime? ParseExifDateString(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            string cleaned = raw.Trim().TrimEnd('\0');
            string[] formats = new string[]
            {
                "yyyy:MM:dd HH:mm:ss",
                "yyyy:MM:dd HH:mm:ssK",
                "yyyy-MM-dd HH:mm:ss",
                "yyyy:MM:dd"
            };

            DateTime dt;
            if (DateTime.TryParseExact(cleaned, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            {
                if (dt.Year >= 1970 && dt.Year <= 2100)
                {
                    return dt;
                }
            }

            return null;
        }

        private static string FallbackFileDate(string filePath)
        {
            try
            {
                DateTime modified = File.GetLastWriteTime(filePath);
                if (modified.Year >= 1970)
                {
                    return FormatDate(modified);
                }
            }
            catch
            {
                // Ignore IO error
            }
            return string.Empty;
        }

        private static string FormatDate(DateTime date)
        {
            return date.ToString("d MMMM yyyy", UkCulture);
        }

        private static BitmapSource ApplyExifOrientation(BitmapSource source, int orientation)
        {
            if (source == null || orientation <= 1 || orientation > 8)
            {
                return source;
            }

            Transform transform = null;
            switch (orientation)
            {
                case 2:
                    transform = new ScaleTransform(-1, 1);
                    break;
                case 3:
                    transform = new RotateTransform(180);
                    break;
                case 4:
                    transform = new ScaleTransform(1, -1);
                    break;
                case 5:
                    TransformGroup tg5 = new TransformGroup();
                    tg5.Children.Add(new RotateTransform(90));
                    tg5.Children.Add(new ScaleTransform(-1, 1));
                    transform = tg5;
                    break;
                case 6:
                    transform = new RotateTransform(90);
                    break;
                case 7:
                    TransformGroup tg7 = new TransformGroup();
                    tg7.Children.Add(new RotateTransform(270));
                    tg7.Children.Add(new ScaleTransform(-1, 1));
                    transform = tg7;
                    break;
                case 8:
                    transform = new RotateTransform(270);
                    break;
            }

            if (transform == null) return source;

            TransformedBitmap tb = new TransformedBitmap();
            tb.BeginInit();
            tb.Source = source;
            tb.Transform = transform;
            tb.EndInit();
            tb.Freeze();
            return tb;
        }
    }
}
