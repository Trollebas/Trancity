using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.IO.Compression;
using System.Windows.Forms;

namespace Trancity
{
    internal static partial class CityPackage
    {
        private sealed class ZipRecord
        {
            internal long Offset;
            internal int Field;
            internal byte[] Bytes;
        }

        private sealed class PackageIndex
        {
            internal long DirectoryOffset;
            internal readonly List<KeyValuePair<string, string>> Files = new List<KeyValuePair<string, string>>();
            internal long Total, Done;
            internal volatile string Status = Localization.Ui("Prepare", "Подготовка карты…", "Preparing map…");
            internal volatile bool Cancel;

            internal void Advance(int bytes)
            {
                if (Cancel) throw new OperationCanceledException();
                System.Threading.Interlocked.Add(ref Done, bytes);
            }
            internal byte[] Comment = new byte[0];
            internal ZipRecord Map;
            internal readonly List<ZipRecord> Records = new List<ZipRecord>();
        }

        // Для открытого архива сохраняем исходные локальные записи ресурсов,
        // включая их сжатые данные, дополнительные поля и дескрипторы.
        private static void CopyBytes(Stream input, Stream output, long count, byte[] buffer, PackageIndex index)
        {
            if (count < 0) throw new InvalidDataException();
            while (count > 0)
            {
                int n = input.Read(buffer, 0, (int)Math.Min(count, buffer.Length));
                if (n == 0) throw new EndOfStreamException();
                output.Write(buffer, 0, n);
                count -= n;
                index.Advance(n);
            }
        }

        private static void ReplaceMap(string archive, string work, string xml, BinaryWriter output,
            PackageIndex index, byte[] buffer)
        {
            using (var input = File.OpenRead(archive))
            {
                Unpack(archive, work, index, false, null, SelectedMap(archive));

                index.Status = Localization.Ui("Update", "Обновление карты…", "Updating map…");
                long begin = index.Map.Offset, end = index.DirectoryOffset;
                foreach (var record in index.Records)
                {
                    if (record != index.Map && record.Offset == begin) throw new InvalidDataException();
                    if (record.Offset > begin) end = Math.Min(end, record.Offset);
                }
                index.Total = index.DirectoryOffset - (end - begin) + new FileInfo(xml).Length;
                CopyBytes(input, output.BaseStream, begin, buffer, index);
                int slot = index.Records.IndexOf(index.Map);
                var header = index.Map.Bytes;
                // Сохраняем регистр имени корневой папки и разделитель пути.
                var enc = (BitConverter.ToUInt16(header, 8) & 2048) != 0 ? Encoding.UTF8 : Encoding.GetEncoding(866);
                string name = enc.GetString(header, 46, BitConverter.ToUInt16(header, 28)).Replace('\\', '/');
                index.Records[slot] = AddFile(output, xml, name, buffer, index);
                long delta = output.BaseStream.Position - end;
                input.Position = end;
                CopyBytes(input, output.BaseStream, index.DirectoryOffset - end, buffer, index);
                foreach (var record in index.Records)
                {
                    if (record.Offset < end) continue;
                    long pos = record.Offset + delta;
                    if (record.Field == 42 && pos >= uint.MaxValue)
                        throw new IOException(Localization.Ui("Offset", "Смещение выходит за пределы ZIP32. Сохраните город отдельно.", "ZIP32 offset limit exceeded. Save the city separately."));
                    Array.Copy(BitConverter.GetBytes(pos), 0, record.Bytes, record.Field, record.Field == 42 ? 4 : 8);
                }
            }
        }

        private static ZipRecord AddFile(BinaryWriter output, string file, string path, byte[] buffer, PackageIndex index)
        {
            var stream = output.BaseStream;
            long offset = stream.Position;
            byte[] name = Encoding.UTF8.GetBytes(path);
            DateTime date = File.GetLastWriteTime(file);
            if (date.Year < 1980 || date.Year > 2107) date = DateTime.Now;
            bool largeOffset = offset >= uint.MaxValue;
            uint crc = uint.MaxValue;
            long length = 0;
            bool compress = new FileInfo(file).Length > 0;
            output.Write(0x04034b50);
            output.Write((ushort)20);
            output.Write((ushort)2048);
            output.Write((ushort)(compress ? 8 : 0));
            output.Write((ushort)((date.Hour << 11) | (date.Minute << 5) | date.Second / 2));
            output.Write((ushort)(((date.Year - 1980) << 9) | (date.Month << 5) | date.Day));
            output.Write(0L);
            output.Write(0);
            output.Write(checked((ushort)name.Length));
            output.Write((ushort)0);
            output.Write(name);
            long start = stream.Position;
            using (var input = File.OpenRead(file))
            using (var zip = compress ? new DeflateStream(stream, CompressionMode.Compress, true) : null)
            {
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
                {
                    ((Stream)zip ?? stream).Write(buffer, 0, n);
                    for (int i = 0; i < n; i++) crc = crcTable[(crc ^ buffer[i]) & 255] ^ (crc >> 8);
                    length += n;
                    index.Advance(n);
                }
            }
            long finish = stream.Position;
            if (length >= uint.MaxValue || finish - start >= uint.MaxValue)
                throw new IOException(Localization.Ui("Size", "Размер отдельного файла достигает 4 ГиБ: ", "File size reaches 4 GiB: ") + file);
            stream.Position = offset + 14;
            output.Write(~crc);
            output.Write((uint)(finish - start));
            output.Write((uint)length);
            // Общие поля локального заголовка и записи центрального каталога.
            stream.Position = offset + 4;
            var fields = new byte[24];
            if (stream.Read(fields, 0, fields.Length) != fields.Length) throw new EndOfStreamException();
            stream.Position = finish;
            using (var memory = new MemoryStream())
            using (var entry = new BinaryWriter(memory))
            {
                entry.Write(0x02014b50);
                entry.Write((ushort)45);
                if (largeOffset) fields[0] = 45;
                entry.Write(fields);
                entry.Write((ushort)(largeOffset ? 12 : 0));
                entry.Write(0L);
                entry.Write((ushort)0);
                entry.Write(largeOffset ? uint.MaxValue : (uint)offset);
                entry.Write(name);
                if (largeOffset)
                {
                    entry.Write((ushort)1);
                    entry.Write((ushort)8);
                    entry.Write(offset);
                }
                return new ZipRecord { Bytes = memory.ToArray(), Offset = offset, Field = largeOffset ? 50 + name.Length : 42 };
            }
        }

        private static void CheckFolder(string folder)
        {
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(Localization.Ui("Link", "Ссылка в папке ресурсов: ", "Link in resource folder: ") + folder);
        }

        private static void AddTree(PackageIndex index, string folder, string path, ResourcePlan plan)
        {
            CheckFolder(folder);
            foreach (string child in Directory.GetFileSystemEntries(folder))
            {
                index.Advance(0);
                string name = Path.GetFileName(child);
                if (path == "Data" && (name.Equals("DeviceOptions", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("DeviceOptions.", StringComparison.OrdinalIgnoreCase))) continue;
                FileAttributes flags = File.GetAttributes(child);
                if ((flags & FileAttributes.ReparsePoint) != 0) throw new IOException(Localization.Ui("Link", "Ссылка в папке ресурсов: ", "Link in resource folder: ") + child);
                bool directory = (flags & FileAttributes.Directory) != 0;
                if (plan != null && !plan.Needed(path, name, directory)) continue;
                if (directory) AddTree(index, child, path + "/" + name, plan);
                else
                {
                    index.Files.Add(new KeyValuePair<string, string>(child, path + "/" + name));
                    index.Total += new FileInfo(child).Length;
                }
            }
        }

        private static void FinishZip(BinaryWriter output, PackageIndex index)
        {
            long start = output.BaseStream.Position;
            foreach (var record in index.Records) output.Write(record.Bytes);
            long end = output.BaseStream.Position;
            int count = index.Records.Count;
            bool large = count >= ushort.MaxValue || start >= uint.MaxValue || end - start >= uint.MaxValue;
            if (large)
            {
                output.Write(0x06064b50);
                output.Write(44L);
                output.Write((ushort)45);
                output.Write((ushort)45);
                output.Write(0L);
                output.Write((long)count);
                output.Write((long)count);
                output.Write(end - start);
                output.Write(start);
                output.Write(0x07064b50);
                output.Write(0);
                output.Write(end);
                output.Write(1);
            }
            output.Write(0x06054b50);
            output.Write(0);
            output.Write((ushort)Math.Min(count, ushort.MaxValue));
            output.Write((ushort)Math.Min(count, ushort.MaxValue));
            output.Write((uint)Math.Min(end - start, uint.MaxValue));
            output.Write(large ? uint.MaxValue : (uint)start);
            output.Write((ushort)index.Comment.Length);
            output.Write(index.Comment);
        }

        private static bool Inside(string file, string folder)
        {
            return file.StartsWith(Path.GetFullPath(folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool SaveArchive(Form owner, World world, string current, string target)
        {
            target = Path.GetFullPath(target);
            var prior = new FileInfo(target);
            bool exists = prior.Exists;
            long previousStamp = exists ? prior.LastWriteTimeUtc.Ticks : 0;
            long previousSize = exists ? prior.Length : 0;
            string id = Guid.NewGuid().ToString("N");
            string work = Path.Combine(Path.GetTempPath(), "Trancity-save-" + id);
            string temp = Path.Combine(Path.GetDirectoryName(target), id + ".tmp");
            Directory.CreateDirectory(work);
            try
            {
                string xml = Path.Combine(Path.GetDirectoryName(target), Path.GetFileNameWithoutExtension(target)
                    + ".ZIP-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture)
                    + "-" + id.Substring(0, 8) + ".city");
                Engine.Logger.Log("SaveZIP", "Recovery file: " + xml);
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                Engine.Logger.Log("SaveZIP", "Starting " + target);
                var index = new PackageIndex();
                string verified = null;
                if (!ShowSaveProgress(owner, index, () => world.Сохранить_город(xml, exists),
                    delegate { verified = WriteArchive(index, current, target, xml, work, temp, prior, exists, previousStamp, previousSize); }))
                {
                    Engine.Logger.Log("SaveZIP", "Cancelled " + target);
                    return false;
                }
                Engine.Logger.Log("SaveZIP", "Saved " + target + " in " + elapsed.ElapsedMilliseconds + " ms");
                // Архив проверен и установлен на место. До этого момента сохраняем копию для восстановления.
                try { File.Delete(xml); }
                catch (Exception ex) { Engine.Logger.Log("SaveZIP", "Recovery file retained: " + ex.Message); }
                source = target;
                city = Root == null ? null : Path.Combine(Path.Combine(Root, "Cities"), Path.GetFileName(verified));
                if (!IsZip(current)) lastResourceCity = current;
                savedName = Path.GetFileNameWithoutExtension(verified);
                SelectMap(target, Path.GetFileName(verified));
                stamp = -1;
                return true;
            }
            finally
            {
                Cleanup(work);
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        private delegate bool SaveSnapshot();

        private static bool ShowSaveProgress(Form owner, PackageIndex index, SaveSnapshot snapshot, MethodInvoker write)
        {
            Exception error = null;
            bool finished = false;
            using (var form = new Form { Text = Localization.Ui("SaveZip", "Сохранение в ZIP", "Saving to ZIP"), StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, ClientSize = new System.Drawing.Size(484, 126) })
            using (var timer = new Timer { Interval = 100 })
            using (var worker = new System.ComponentModel.BackgroundWorker())
            {
                var label = new Label { Left = 16, Top = 15, Width = 452, AutoEllipsis = true, UseMnemonic = false, Text = index.Status };
                var bar = new ProgressBar { Left = 16, Top = 44, Width = 452, Style = ProgressBarStyle.Marquee };
                var cancel = new Button { Left = 368, Top = 84, Width = 100, Text = Localization.Ui("Cancel", "Отмена", "Cancel") };
                form.Controls.AddRange(new Control[] { label, bar, cancel });
                cancel.Click += delegate { index.Cancel = true; cancel.Enabled = false; };
                form.FormClosing += delegate(object sender, FormClosingEventArgs e) {
                    if (!finished) { e.Cancel = true; cancel.PerformClick(); }
                };
                timer.Tick += delegate {
                    long total = System.Threading.Interlocked.Read(ref index.Total);
                    long done = System.Threading.Interlocked.Read(ref index.Done);
                    if (total > 0 && done > 0)
                    {
                        bar.Style = ProgressBarStyle.Continuous;
                        bar.Value = (int)Math.Min(99, done * 100 / total);
                    }
                    label.Text = index.Cancel ? Localization.Ui("Cancelling", "Отмена…", "Cancelling…") : (done > 0 ? bar.Value + "%   " : "") + index.Status;
                };
                worker.DoWork += delegate { write(); };
                worker.RunWorkerCompleted += delegate(object sender, System.ComponentModel.RunWorkerCompletedEventArgs e) {
                    timer.Stop();
                    error = e.Error;
                    if (error == null) bar.Value = 100;
                    finished = true;
                    form.Close();
                };
                form.Shown += delegate {
                    form.Refresh();
                    try
                    {
                        if (snapshot())
                        {
                            timer.Start();
                            worker.RunWorkerAsync();
                            return;
                        }
                        error = new OperationCanceledException();
                    }
                    catch (Exception ex) { error = ex; }
                    finished = true;
                    form.Close();
                };
                form.ShowDialog(owner);
            }
            if (error is OperationCanceledException) return false;
            if (error != null) throw new IOException(error.Message, error);
            return finished;
        }

        private static string WriteArchive(PackageIndex index, string current, string target, string xml,
            string work, string temp, FileInfo prior, bool exists, long previousStamp, long previousSize)
        {
            // При записи в открытый ZIP заменяем выбранную карту с сохранением остальных
            // записей архива. Для другого пути собираем новый пакет из ресурсов карты.
            string original = IsZip(current) && string.Equals(Path.GetFullPath(current), target, StringComparison.OrdinalIgnoreCase)
                ? Path.GetFullPath(current) : null;
            if (IsZip(current) && original == null)
                current = Root != null ? city : lastResourceCity;
            current = OriginalCity(current);
            string baseName = Path.GetFileNameWithoutExtension(string.IsNullOrEmpty(current) ? target : current);
            string assets = string.IsNullOrEmpty(current) ? null : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(current)), baseName);
            string data = Data("");
            if (original == null && (Inside(target, data) || (assets != null && Inside(target, assets))))
                throw new IOException(Localization.Ui("Outside", "Сохраните ZIP вне Data и папки ресурсов города.", "Save the ZIP outside Data and the city resource folder."));

            index.Status = Localization.Ui("Count", "Подсчёт файлов…", "Counting files…");
            var buffer = new byte[65536];
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var writer = new BinaryWriter(stream))
            {
                if (original != null) ReplaceMap(original, work, xml, writer, index, buffer);
                else
                {
                    index.Total = new FileInfo(xml).Length;
                    index.Files.Add(new KeyValuePair<string, string>(xml, "Cities/" + baseName + ".city"));
                    var plan = new ResourcePlan(index, xml, data);
                    if (assets != null && Directory.Exists(assets)) AddTree(index, assets, "Cities/" + baseName, null);
                    AddTree(index, data, "Data", plan);
                    plan.AddSky();
                    int number = 0;
                    foreach (var file in index.Files)
                    {
                        index.Status = Localization.Ui("Pack", "Упаковка ", "Packing ") + (++number) + Localization.Ui("Of", " из ", " of ") + index.Files.Count + "   " + Path.GetFileName(file.Key);
                        index.Records.Add(AddFile(writer, file.Key, file.Value, buffer, index));
                    }
                }
                FinishZip(writer, index);
            }
            // Перечитываем каталог и распаковываем только карту с проверкой CRC.
            index.Status = Localization.Ui("Verify", "Проверка архива…", "Verifying archive…");
            string verified = Unpack(temp, work, null, true, null, original == null ? null : SelectedMap(original));
            if (new FileInfo(verified).Length != new FileInfo(xml).Length) throw new InvalidDataException();
            index.Advance(0);
            if (exists)
            {
                // Пока создавался временный архив, исходный файл мог измениться.
                // Сверяем размер и время последней записи непосредственно перед заменой.
                prior.Refresh();
                if (!prior.Exists || prior.Length != previousSize || prior.LastWriteTimeUtc.Ticks != previousStamp)
                    throw new IOException(Localization.Ui("Conflict", "Во время сохранения ZIP был изменён другой программой.", "Another program changed the ZIP while it was being saved."));
                File.Replace(temp, target, null);
            }
            else File.Move(temp, target);
            return verified;
        }

        private static string savedName, lastResourceCity;
    }
}
