using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Forms;

namespace Trancity
{
    // Загрузчикам SlimDX нужны настоящие пути. На диск попадают только ресурсы
    // выбранной карты, в отдельный каталог на время работы процесса.
    internal static partial class CityPackage
    {
        internal static string Filter => Localization.Ui("OpenFilter", "Города Trancity (*.city, *.zip)|*.city;*.zip|ZIP (*.zip)|*.zip|City (*.city)|*.city|Все файлы (*.*)|*.*", "Trancity cities (*.city, *.zip)|*.city;*.zip|ZIP (*.zip)|*.zip|City (*.city)|*.city|All files (*.*)|*.*");
        internal static string Root { get; private set; }
        internal static bool EditorOnly { get; private set; }
        private static string source, city;
        private static long size, stamp;
        private static readonly List<string> temporary = new List<string>();
        private static readonly uint[] crcTable = new uint[256];

        static CityPackage()
        {
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int j = 0; j < 8; j++) c = (c >> 1) ^ ((c & 1) == 0 ? 0u : 0xedb88320u);
                crcTable[i] = c;
            }
            AppDomain.CurrentDomain.ProcessExit += delegate {
                foreach (string dir in temporary) Cleanup(dir);
            };
        }

        private static void Cleanup(string dir)
        {
            try { Directory.Delete(dir, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static string EditorFilter => Filter.Replace("*.city;*.zip|", "*.city;*.zip;*.city.bak;*.city.loadbak|"
            + Localization.Ui("BackupFilter", "Резервные копии городов", "City backups") + "|*.city.bak;*.city.loadbak|");

        internal static string OriginalCity(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            return path.EndsWith(".city.loadbak", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".city.bak", StringComparison.OrdinalIgnoreCase)
                ? Path.ChangeExtension(path, null) : path;
        }

        internal static bool IsZip(string path) => string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase);
        internal static string DisplayName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            bool zip = IsZip(path);
            if (zip && savedName != null && string.Equals(source, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                return savedName + " (ZIP)";
            if (zip && city != null && string.Equals(source, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                path = city;
            return Path.GetFileNameWithoutExtension(path) + (zip ? " (ZIP)" : "");
        }

        internal static string Data(string relative) => Path.Combine(Path.Combine(Root ?? Application.StartupPath, "Data"), relative);
        internal static string CityDir(string path) => Path.Combine(Root == null ? Path.Combine(Application.StartupPath, "Cities") :
            Path.GetDirectoryName(city), Path.GetFileNameWithoutExtension(Root == null ? path : city));

        // Путь к ZIP и имя карты внутри него храним вместе. При смене архива
        // SelectedMap не должен вернуть карту из предыдущей сборки.
        private static string chosenArchive, chosenMap;

        internal static void SelectMap(string path, string name)
        {
            chosenArchive = IsZip(path) ? Path.GetFullPath(path) : null;
            chosenMap = chosenArchive == null ? null : name;
        }

        internal static string SelectedMap(string path)
        {
            return IsZip(path) && string.Equals(chosenArchive, Path.GetFullPath(path),
                StringComparison.OrdinalIgnoreCase) ? chosenMap : null;
        }

        // Для меню достаточно прочитать имена карт внутри ZIP. Для обычной карты
        // источником списка служит каталог, в котором лежит выбранный файл.
        internal static string[] Maps(string path)
        {
            var names = new List<string>();
            if (IsZip(path))
                Unpack(path, Path.GetTempPath().TrimEnd('\\'), null, false, names);
            else
            {
                string folder = string.IsNullOrEmpty(path) ? Path.Combine(Application.StartupPath, "Cities")
                    : Path.GetDirectoryName(Path.GetFullPath(path));
                if (Directory.Exists(folder))
                    foreach (string file in Directory.GetFiles(folder, "*.city"))
                        if (string.Equals(Path.GetExtension(file), ".city", StringComparison.OrdinalIgnoreCase))
                            names.Add(Path.GetFileName(file));
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names.ToArray();
        }

        internal static bool ChooseMap(Form owner, string path)
        {
            if (!IsZip(path)) return true;
            var names = Maps(path);
            if (names.Length == 1) { SelectMap(path, names[0]); return true; }
            using (var dialog = new Form())
            {
                dialog.Text = Localization.Ui("ChooseZipCity", "Выберите город из ZIP", "Choose a city from ZIP");
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MinimizeBox = dialog.MaximizeBox = dialog.ShowInTaskbar = false;
                dialog.ClientSize = new System.Drawing.Size(382, 286);
                var list = new ListBox { Left = 12, Top = 12, Width = 358, Height = 228,
                    IntegralHeight = false, HorizontalScrollbar = true };
                list.Items.AddRange(names);
                list.SelectedIndex = Math.Max(0, Array.IndexOf(names, SelectedMap(path)));
                var ok = new Button { Left = 160, Top = 250, Width = 100, Text = "OK", DialogResult = DialogResult.OK };
                var cancel = new Button { Left = 270, Top = 250, Width = 100,
                    Text = Localization.Ui("Cancel", "Отмена", "Cancel"), DialogResult = DialogResult.Cancel };
                dialog.Controls.AddRange(new Control[] { list, ok, cancel });
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                list.DoubleClick += delegate { if (list.SelectedIndex >= 0) dialog.DialogResult = DialogResult.OK; };
                if (dialog.ShowDialog(owner) != DialogResult.OK || list.SelectedIndex < 0) return false;
                SelectMap(path, names[list.SelectedIndex]);
                return true;
            }
        }

        internal static string Open(string path, bool editor)
        {
            string next = null, resolved = path;
            if (IsZip(path))
            {
                var file = new FileInfo(path);
                if (source == file.FullName && stamp == file.LastWriteTimeUtc.Ticks && size == file.Length && File.Exists(city))
                {
                    next = Root;
                    resolved = city;
                    string wanted = SelectedMap(path);
                    if (!string.IsNullOrEmpty(wanted) && Path.GetFileName(wanted) == wanted &&
                        string.Equals(Path.GetExtension(wanted), ".city", StringComparison.OrdinalIgnoreCase))
                    {
                        string candidate = Path.Combine(Path.GetDirectoryName(city), wanted);
                        if (File.Exists(candidate)) resolved = candidate;
                    }
                }
                else
                {
                    next = Path.Combine(Path.GetTempPath(), "Trancity-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(next);
                    try { resolved = Unpack(file.FullName, next, null, false, null, SelectedMap(path)); }
                    catch { Cleanup(next); throw; }
                    temporary.Add(next);
                    savedName = null;
                    source = file.FullName;
                    stamp = file.LastWriteTimeUtc.Ticks;
                    size = file.Length;
                }
                SelectMap(path, Path.GetFileName(resolved));
                if (city != resolved) savedName = null;
                city = resolved;
            }
            else source = null;
            bool only = next != null && editor;
            if (Root != next || EditorOnly != only)
            {
                string previous = Root;
                Root = next;
                city = resolved;
                EditorOnly = only;
                Модели.Reload();
                ObjectLoader.Reload();
                SplineLoader.Reload();
                Common.MeshObject.ReloadShared();
                if (previous != null && previous != Root)
                {
                    Cleanup(previous);
                    if (!Directory.Exists(previous)) temporary.Remove(previous);
                }
            }
            return resolved;
        }

        private static string ReadEntryName(BinaryReader reader, int flags, int length)
        {
            var encoding = (flags & 2048) != 0 ? new UTF8Encoding(false, true) : Encoding.GetEncoding(866);
            return encoding.GetString(reader.ReadBytes(length)).Replace('/', '\\');
        }

        // Data can precede Cities. Choose one build before extracting any entries.
        private static string FindBuildPrefix(BinaryReader reader, long count)
        {
            Stream stream = reader.BaseStream;
            string prefix = "";
            int bestDepth = int.MaxValue;
            for (long i = 0; i < count; i++)
            {
                if (reader.ReadUInt32() != 0x02014b50)
                    throw new InvalidDataException(Localization.Ui("Corrupt", "Повреждён каталог ZIP.", "Damaged ZIP directory."));
                stream.Position += 4;
                int flags = reader.ReadUInt16();
                stream.Position += 18;
                int length = reader.ReadUInt16(), extra = reader.ReadUInt16(), comment = reader.ReadUInt16();
                stream.Position += 12;
                string name = ReadEntryName(reader, flags, length);
                stream.Position += extra + comment;
                if (!name.EndsWith(".city", StringComparison.OrdinalIgnoreCase)) continue;
                string[] parts = name.Split('\\');
                int depth = parts.Length - 2;
                if (depth < 0 || depth >= bestDepth || !parts[depth].Equals("Cities", StringComparison.OrdinalIgnoreCase)) continue;
                if (depth == 0) return "";
                prefix = string.Join("\\", parts, 0, depth) + "\\";
                bestDepth = depth;
            }
            return prefix;
        }

        // Центральный каталог содержит размеры и для ZIP с дескрипторами данных.
        private static string Unpack(string archive, string root, PackageIndex index = null, bool verifyCityOnly = false,
            List<string> catalog = null, string wanted = null)
        {
            using (var stream = File.OpenRead(archive))
            using (var reader = new BinaryReader(stream))
            {
                long tail = Math.Max(0, stream.Length - 65557);
                stream.Position = tail;
                byte[] end = reader.ReadBytes((int)(stream.Length - tail));
                int p = end.Length - 22;
                while (p >= 0 && (BitConverter.ToUInt32(end, p) != 0x06054b50 ||
                       p + 22 + BitConverter.ToUInt16(end, p + 20) != end.Length)) p--;
                if (p < 0) throw new InvalidDataException(Localization.Ui("Directory", "Не найден каталог ZIP.", "ZIP directory not found."));
                long count = BitConverter.ToUInt16(end, p + 10), start = BitConverter.ToUInt32(end, p + 16);
                if (count == 65535 || start == uint.MaxValue)
                {
                    stream.Position = tail + p - 20;
                    if (reader.ReadUInt32() != 0x07064b50 || reader.ReadUInt32() != 0) throw new InvalidDataException();
                    stream.Position = reader.ReadInt64();
                    if (reader.ReadUInt32() != 0x06064b50) throw new InvalidDataException();
                    stream.Position += 28;
                    count = reader.ReadInt64();
                    stream.Position += 8;
                    start = reader.ReadInt64();
                }
                if (count < 1 || count > 250000) throw new InvalidDataException(Localization.Ui("FileCount", "Недопустимое количество файлов ZIP.", "Invalid ZIP entry count."));
                if (index != null)
                {
                    index.DirectoryOffset = start;
                    index.Comment = new byte[end.Length - p - 22];
                    Array.Copy(end, p + 22, index.Comment, 0, index.Comment.Length);
                }
                stream.Position = start;
                string prefix = FindBuildPrefix(reader, count);
                stream.Position = start;
                byte[] buffer = new byte[65536];
                string map = null;
                long remaining = 32L << 30;
                for (long i = 0; i < count; i++)
                {
                    long record = stream.Position;
                    if (reader.ReadUInt32() != 0x02014b50) throw new InvalidDataException(Localization.Ui("Corrupt", "Повреждён каталог ZIP.", "Damaged ZIP directory."));
                    stream.Position += 4;
                    int flags = reader.ReadUInt16(), method = reader.ReadUInt16();
                    stream.Position += 4;
                    uint checksum = reader.ReadUInt32();
                    long compressed = reader.ReadUInt32(), length = reader.ReadUInt32();
                    int nameLength = reader.ReadUInt16(), extra = reader.ReadUInt16(), comment = reader.ReadUInt16();
                    stream.Position += 8;
                    long offset = reader.ReadUInt32();
                    int offsetField = 42;
                    string name = ReadEntryName(reader, flags, nameLength);
                    long next = stream.Position + extra + comment;
                    if (length == uint.MaxValue || compressed == uint.MaxValue || offset == uint.MaxValue)
                    {
                        while (stream.Position + 4 <= next - comment)
                        {
                            int tag = reader.ReadUInt16(), bytes = reader.ReadUInt16();
                            if (tag != 1) { stream.Position += bytes; continue; }
                            if (length == uint.MaxValue) length = reader.ReadInt64();
                            if (compressed == uint.MaxValue) compressed = reader.ReadInt64();
                            if (offset == uint.MaxValue)
                            {
                                offsetField = checked((int)(stream.Position - record));
                                offset = reader.ReadInt64();
                            }
                            break;
                        }
                    }
                    stream.Position = next;
                    if (index != null)
                    {
                        if (next > stream.Length || offset < 0 || offset >= start) throw new InvalidDataException();
                        stream.Position = record;
                        index.Records.Add(new ZipRecord { Offset = offset, Field = offsetField, Bytes = reader.ReadBytes(checked((int)(next - record))) });
                    }
                    if (name.EndsWith("\\")) continue;
                    string[] parts = name.Split('\\');
                    foreach (string part in parts)
                        if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                            throw new InvalidDataException(Localization.Ui("Path", "Недопустимый путь ZIP: ", "Invalid ZIP path: ") + name);
                    // Validate the full path above, then strip only the chosen folder boundary.
                    if (prefix.Length != 0)
                    {
                        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        name = name.Substring(prefix.Length);
                        parts = name.Split('\\');
                    }
                    bool data = parts[0].Equals("Data", StringComparison.OrdinalIgnoreCase);
                    if (parts.Length < 2 || (!data && !parts[0].Equals("Cities", StringComparison.OrdinalIgnoreCase))) continue;
                    if (data && parts[1].StartsWith("DeviceOptions", StringComparison.OrdinalIgnoreCase)) continue;
                    string target = Path.GetFullPath(Path.Combine(root, name));
                    if (!target.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                    if (!data && parts.Length == 2 && Path.GetExtension(name).Equals(".city", StringComparison.OrdinalIgnoreCase))
                    {
                        if (catalog != null) catalog.Add(parts[1]);
                        if (map == null || string.Equals(parts[1], wanted, StringComparison.OrdinalIgnoreCase))
                        {
                            map = target;
                            if (index != null) index.Map = index.Records[index.Records.Count - 1];
                        }
                    }
                    if ((flags & 1) != 0 || (method != 0 && method != 8)) throw new InvalidDataException(Localization.Ui("Format", "Нужен ZIP без пароля, Store или Deflate.", "Use a ZIP without a password, with Store or Deflate compression."));
                    if (length < 0 || length > remaining || compressed < 0 || offset < 0) throw new InvalidDataException(Localization.Ui("ZipSize", "Недопустимый размер ZIP.", "Invalid ZIP size."));
                    remaining -= length;
                    if (catalog != null || index != null || (verifyCityOnly && (target != map ||
                        (!string.IsNullOrEmpty(wanted) && !string.Equals(Path.GetFileName(target), wanted, StringComparison.OrdinalIgnoreCase))))) continue;
                    stream.Position = offset;
                    if (reader.ReadUInt32() != 0x04034b50) throw new InvalidDataException();
                    stream.Position += 22;
                    int skip = reader.ReadUInt16() + reader.ReadUInt16();
                    stream.Position += skip;
                    if (compressed > start - stream.Position || (method == 0 && length != compressed)) throw new InvalidDataException();
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    uint crc = uint.MaxValue;
                    using (var output = File.Open(target, FileMode.CreateNew, FileAccess.Write))
                    using (var inflater = method == 8 ? new DeflateStream(stream, CompressionMode.Decompress, true) : null)
                    {
                        Stream input = (Stream)inflater ?? stream;
                        while (length > 0)
                        {
                            int n = input.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
                            if (n == 0) throw new EndOfStreamException(name);
                            output.Write(buffer, 0, n);
                            for (int j = 0; j < n; j++) crc = crcTable[(crc ^ buffer[j]) & 255] ^ (crc >> 8);
                            length -= n;
                        }
                    }
                    if (~crc != checksum) throw new InvalidDataException(Localization.Ui("Checksum", "Ошибка контрольной суммы: ", "Checksum mismatch: ") + name);
                    stream.Position = next;
                }
                if (map == null) throw new InvalidDataException(Localization.Ui("NotFound", "В ZIP не найден Cities\\имя.city.", "Cities\\name.city was not found in the ZIP."));
                if ((index != null || verifyCityOnly) && !string.IsNullOrEmpty(wanted) &&
                    !string.Equals(Path.GetFileName(map), wanted, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Localization.Ui("NotFound", "В ZIP не найден Cities\\имя.city.", "Cities\\name.city was not found in the ZIP."));
                return map;
            }
        }
    }
}
