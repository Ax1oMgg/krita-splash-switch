using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static partial class SplashSwitch
{
    private const string Title = "Заставка Krita";
    private const string Library = "krita.dll";
    private const int LibraryLength = 7813848;
    private const int ResourceOffset = 4476516;
    private const int ResourceCapacity = 3220582;
    private const string OriginalHash = "4ad547804c09ad0806fca05ba4afbcb1f86d74700d518548e55874a03cee37d9";
    private const string OutsideResourceHash = "7e9f7d132236d9892ddb11a3c91ab6a4e2fbaca7eb6ba281daf63681532af6c7";
    private static readonly byte[] Marker = Encoding.ASCII.GetBytes("KritaSplashSwitch-v1");
    private static readonly byte[] PngSignature = {137, 80, 78, 71, 13, 10, 26, 10};
    private static readonly int MarkerOffset = ResourceOffset + 4 + ResourceCapacity - Marker.Length;
    private static readonly string Artwork = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "splash.png");
    private static readonly string InstallBin = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Krita (x64)\bin");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileEx(string from, string to, int flags);

    [STAThread]
    private static int Main(string[] args)
    {
#if TESTING
        if ((args.Length == 3 || args.Length == 4) &&
            (args[0] == "--fixture-apply" || args[0] == "--fixture-restore"))
        {
            try
            {
                Console.WriteLine(Change(args[1], args[0] == "--fixture-restore", args[2], false,
                    args.Length == 4 ? args[3] : ""));
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
#endif
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length == 0)
        {
            ShowControls();
            return 0;
        }
        if (args.Length == 0 || args.Length > 2 ||
            (args[0] != "--apply" && args[0] != "--restore") ||
            (args[0] == "--restore" && args.Length != 1))
            return 2;

        try
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new InvalidOperationException("Для замены DLL нужны права администратора. " +
                        "Запусти операцию через окно заставки и подтверди запрос Windows.");
            }
            using (var mutex = new Mutex(false, @"Global\KritaSplashSwitch-4ad54780"))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                    throw new InvalidOperationException("Другая операция с заставкой уже выполняется.");
                try
                {
                    bool restore = args[0] == "--restore";
                    string credit = restore ? "" : args.Length == 2 ? DecodeCreditArgument(args[1]) : ReadCredit();
                    if (!WaitForKritaToExit())
                        return 0;
                    var message = Change(InstallBin, restore, Artwork, true, credit);
                    MessageBox.Show(message, Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                finally { mutex.ReleaseMutex(); }
            }
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    private static void ShowControls()
    {
        using (var window = new Form())
        {
            window.Text = Title;
            window.StartPosition = FormStartPosition.CenterScreen;
            window.ClientSize = new Size(480, 186);
            window.FormBorderStyle = FormBorderStyle.FixedDialog;
            window.MaximizeBox = false;
            var hint = new Label
            {
                Text = "При сохранении splash.kra экспортируй картинку в splash.png.\r\n" +
                    "Заставка изменится при следующем запуске Krita.",
                AutoSize = true, Location = new Point(14, 14)
            };
            var creditLabel = new Label
            {
                Text = "Подпись автора (пустое поле оставляет штатную)",
                AutoSize = true, Location = new Point(14, 63)
            };
            var credit = new TextBox {Location = new Point(14, 86), Width = 451, MaxLength = MaxCreditLength};
            try { credit.Text = ReadCredit(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            var apply = new Button {Text = "Обновить заставку", Location = new Point(14, 128), Size = new Size(220, 32)};
            var restore = new Button {Text = "Вернуть штатную", Location = new Point(245, 128), Size = new Size(220, 32)};
            apply.Click += (sender, e) => RequestChange(window, false, credit.Text);
            restore.Click += (sender, e) => RequestChange(window, true, "");
            window.Controls.AddRange(new Control[] {hint, creditLabel, credit, apply, restore});
            Application.Run(window);
        }
    }

    private static void RequestChange(Form parent, bool restore, string credit)
    {
        string note = restore
            ? "Будут восстановлены исходные файлы с подписями разработчика."
            : "Замена фона и подписи нарушает цифровые подписи изменённых DLL. Оригиналы будут сохранены.";
        note += "\r\n\r\nПосле подтверждения Windows сохрани документы и закрой Krita. " +
            "Дождись сообщения об окончании, прежде чем открывать её снова.";
        if (MessageBox.Show(parent, note, Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.OK)
            return;

        try
        {
            if (!restore)
                WriteCredit(credit);
            using (Process.Start(new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = restore ? "--restore" : "--apply b64:" + Convert.ToBase64String(CreditEncoding.GetBytes(credit)),
                WorkingDirectory = Environment.SystemDirectory,
                UseShellExecute = true,
                Verb = "runas"
            })) {}
            parent.Close();
        }
        catch (Win32Exception ex)
        {
            if (ex.NativeErrorCode != 1223)
                MessageBox.Show(parent, ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(parent, ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string[] OpenKritaInstances()
    {
        var instances = new List<string>();
        foreach (string name in new[] { "krita", "kritarunner", "kritarunner.com" })
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        if (process.HasExited)
                            continue;
                        string window = process.MainWindowTitle;
                        instances.Add("PID " + process.Id + " — " + name + " — " +
                            (window.Length == 0 ? "без видимого окна" : window));
                    }
                    catch (InvalidOperationException) {}
                }
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        return instances.ToArray();
    }

    private static bool WaitForKritaToExit()
    {
        if (OpenKritaInstances().Length == 0)
            return true;

        using (var window = new Form())
        using (var timer = new System.Windows.Forms.Timer())
        {
            window.Text = "Заставка Krita — ожидание закрытия";
            window.StartPosition = FormStartPosition.CenterScreen;
            window.ClientSize = new Size(520, 195);
            window.FormBorderStyle = FormBorderStyle.FixedDialog;
            window.MaximizeBox = false;
            window.MinimizeBox = false;
            var instructions = new Label
            {
                Text = "Сохрани документы и закрой все окна Krita. Если окно уже закрыто, " +
                    "ниже видно, остался ли процесс в диспетчере задач.",
                Location = new Point(14, 14), Size = new Size(492, 39)
            };
            var instances = new TextBox
            {
                ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
                Location = new Point(14, 54), Size = new Size(492, 79)
            };
            var time = new Label { Location = new Point(14, 155), AutoSize = true };
            var cancel = new Button
            {
                Text = "Отмена", Location = new Point(399, 147), Size = new Size(107, 30),
                DialogResult = DialogResult.Cancel
            };
            window.CancelButton = cancel;
            window.Controls.AddRange(new Control[] { instructions, instances, time, cancel });
            var wait = Stopwatch.StartNew();
            var limit = TimeSpan.FromMinutes(10);
            string[] timedOut = null;
            EventHandler refresh = delegate
            {
                var open = OpenKritaInstances();
                if (open.Length == 0)
                    window.DialogResult = DialogResult.OK;
                else if (wait.Elapsed >= limit)
                {
                    timedOut = open;
                    window.DialogResult = DialogResult.Cancel;
                }
                else
                {
                    string listing = string.Join(Environment.NewLine, open);
                    if (instances.Text != listing)
                        instances.Text = listing;
                    time.Text = "До отмены: " + (limit - wait.Elapsed).ToString(@"m\:ss");
                }
            };
            timer.Interval = 400;
            timer.Tick += refresh;
            window.Shown += delegate { refresh(null, EventArgs.Empty); timer.Start(); };
            var answer = window.ShowDialog();
            timer.Stop();
            if (timedOut != null)
                throw new InvalidOperationException("Процессы Krita всё ещё работают. Изменение отменено.\r\n\r\n" +
                    string.Join(Environment.NewLine, timedOut));
            return answer == DialogResult.OK;
        }
    }

    private sealed class LibraryChange
    {
        internal string Path;
        internal string Backup;
        internal byte[] Current;
        internal byte[] Original;
        internal byte[] Next;
        internal bool HasBackup;
    }

    private static string Change(string directory, bool restore, string pngPath, bool checkProcesses, string credit)
    {
        directory = Path.GetFullPath(directory);
        for (var dir = new DirectoryInfo(directory); dir != null; dir = dir.Parent)
            RejectReparsePoint(dir.FullName);

        ValidateCredit(credit);
        var artworkChange = PrepareChange(directory, Library, LibraryLength, OriginalHash, IsOurPatch,
            restore ? (Func<byte[], byte[]>)null : source => BuildPatch(source, ReadArtwork(pngPath)));
        var creditChange = PrepareChange(directory, CreditLibrary, CreditLibraryLength, OriginalCreditHash,
            IsCreditPatch, restore || credit.Length == 0 ? (Func<byte[], byte[]>)null : source => BuildCreditPatch(source, credit));
        var changes = new[] { artworkChange, creditChange };
        if (artworkChange == null && creditChange == null)
            return restore ? "Штатная заставка уже активна." : "Фон и подпись уже применены.";

        foreach (var change in changes)
        {
            if (change == null || change.HasBackup)
                continue;
            Publish(directory, change.Backup, change.Original, false, delegate { });
            CheckHash(change.Backup, change.Original);
        }

        var committed = new Stack<LibraryChange>();
        try
        {
            foreach (var change in changes)
            {
                if (change == null)
                    continue;
                Publish(directory, change.Path, change.Next, true,
                    () => CheckBeforeReplace(change.Path, change.Current, checkProcesses));
                committed.Push(change);
                CheckHash(change.Path, change.Next);
            }
        }
        catch (Exception updateError)
        {
            bool reverted = true;
            while (committed.Count > 0)
            {
                var change = committed.Pop();
                try
                {
                    Publish(directory, change.Path, change.Current, true,
                        () => CheckBeforeReplace(change.Path, change.Next, checkProcesses));
                    CheckHash(change.Path, change.Current);
                }
                catch (Exception)
                {
                    reverted = false;
                }
            }
            if (!reverted)
                throw new IOException("Операция прервана, автоматический откат не завершился. " +
                    "Резервные копии сохранены. Закрой Krita и выбери «Вернуть штатную».\r\n" + updateError.Message, updateError);
            throw;
        }
        return restore ? "Штатная заставка восстановлена. Можно открыть Krita."
            : "Своя заставка применена. Можно открыть Krita.";
    }

    private static LibraryChange PrepareChange(string directory, string name, int length, string stockHash,
        Func<byte[], bool> isRecognizedPatch, Func<byte[], byte[]> build)
    {
        string target = Path.Combine(directory, name);
        byte[] current = ReadLibrary(target, length);
        bool isOriginal = Hash(current) == stockHash;
        if (isOriginal && build == null)
            return null;
        if (!isOriginal && !isRecognizedPatch(current))
            throw new InvalidOperationException("Непроверенная или изменённая библиотека: " + name + ". Изменение отменено.");

        string backup = target + ".splash-original-" + stockHash.Substring(0, 8);
        bool hasBackup = File.Exists(backup);
        if (!hasBackup && !isOriginal)
            throw new FileNotFoundException("Резервная копия отсутствует: " + name + ". Переустанови эту версию Krita.");
        byte[] original = hasBackup ? ReadLibrary(backup, length) : current;
        if (Hash(original) != stockHash)
            throw new InvalidDataException("Резервная копия не совпадает с оригиналом: " + name);
        byte[] next = build == null ? original : build(original);
        if (Hash(next) == Hash(current))
            return null;
        return new LibraryChange
        {
            Path = target, Backup = backup, Current = current, Original = original, Next = next, HasBackup = hasBackup
        };
    }

    private static void CheckBeforeReplace(string path, byte[] expected, bool checkProcesses)
    {
        if (checkProcesses && OpenKritaInstances().Length != 0)
            throw new IOException("Krita снова запущена. Изменение остановлено.");
        CheckHash(path, expected);
    }

    private static void CheckHash(string path, byte[] expected)
    {
        if (Hash(ReadLibrary(path, expected.Length)) != Hash(expected))
            throw new IOException("Файл не прошёл проверку: " + Path.GetFileName(path));
    }

    private static void Publish(string dir, string target, byte[] bytes, bool replace, Action beforeMove)
    {
        string stage = Path.Combine(dir, ".krita-splash-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes, 0, bytes.Length);
                output.Flush(true);
            }
            CheckHash(stage, bytes);
            const int writeThrough = 8;
            const int replaceExisting = 1;
            const int accessDenied = 5;
            const int sharingViolation = 32;
            const int lockViolation = 33;
            var retry = Stopwatch.StartNew();
            while (true)
            {
                beforeMove();
                if (MoveFileEx(stage, target, writeThrough | (replace ? replaceExisting : 0)))
                    break;
                int code = Marshal.GetLastWin32Error();
                bool retryable = code == accessDenied || code == sharingViolation || code == lockViolation;
                if (!replace || !retryable || retry.Elapsed >= TimeSpan.FromSeconds(5))
                {
                    var error = new Win32Exception(code);
                    throw new IOException("Windows не смогла заменить " + Path.GetFileName(target) +
                        " (код " + code + ").\r\n" + error.Message, error);
                }
                Thread.Sleep(350);
            }
        }
        finally
        {
            if (File.Exists(stage))
            {
                try { File.Delete(stage); } catch (IOException) {} catch (UnauthorizedAccessException) {}
            }
        }
    }

    private static void RejectReparsePoint(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Путь к DLL перенаправлен. Изменение отменено.");
    }

    private static byte[] ReadLibrary(string path, int length)
    {
        RejectReparsePoint(path);
        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (input.Length != length)
                throw new InvalidDataException("Размер DLL не совпадает с проверенной сборкой Krita 5.3.5.");
            var bytes = new byte[length];
            using (var reader = new BinaryReader(input))
            {
                if (reader.Read(bytes, 0, bytes.Length) != bytes.Length)
                    throw new EndOfStreamException();
            }
            return bytes;
        }
    }

    private static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    private static bool HasBytes(byte[] bytes, int offset, byte[] expected)
    {
        for (int i = 0; i < expected.Length; i++)
            if (bytes[offset + i] != expected[i])
                return false;
        return true;
    }

    private static bool IsOurPatch(byte[] bytes)
    {
        if (!HasBytes(bytes, MarkerOffset, Marker))
            return false;
        var outside = new byte[bytes.Length - ResourceCapacity - 4];
        Buffer.BlockCopy(bytes, 0, outside, 0, ResourceOffset);
        int end = ResourceOffset + 4 + ResourceCapacity;
        Buffer.BlockCopy(bytes, end, outside, ResourceOffset, bytes.Length - end);
        return Hash(outside) == OutsideResourceHash;
    }

    private static int ReadBigEndian(byte[] bytes, int offset)
    {
        return (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
    }

    private static byte[] BuildPatch(byte[] original, byte[] png)
    {
        if (ReadBigEndian(original, ResourceOffset) != ResourceCapacity ||
            !HasBytes(original, ResourceOffset + 4, PngSignature) ||
            Hash(original) != OriginalHash)
            throw new InvalidDataException("Запись Qt с картинкой не совпадает с проверенной сборкой.");

        var next = (byte[])original.Clone();
        // Qt stores uncompressed resource blobs as a big-endian size followed by bytes.
        // Keep the remaining resources at their original offsets.
        Array.Clear(next, ResourceOffset, ResourceCapacity + 4);
        for (int i = 0; i < 4; i++)
            next[ResourceOffset + i] = (byte)(png.Length >> (24 - i * 8));
        Buffer.BlockCopy(png, 0, next, ResourceOffset + 4, png.Length);
        Buffer.BlockCopy(Marker, 0, next, MarkerOffset, Marker.Length);
        if (!IsOurPatch(next))
            throw new InvalidDataException("Проверка границ PNG внутри DLL не прошла.");
        return next;
    }

    private static byte[] ReadArtwork(string path)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length < 33 || stream.Length > 48 * 1024 * 1024)
                throw new InvalidDataException("Размер splash.png вне допустимого диапазона (до 48 МБ).");
            var header = new byte[24];
            if (stream.Read(header, 0, header.Length) != header.Length || !HasBytes(header, 0, PngSignature))
                throw new InvalidDataException("Нужен корректный файл splash.png.");
            int width = ReadBigEndian(header, 16);
            int height = ReadBigEndian(header, 20);
            if (width < 2 || width > 8192 || height < 1 || height > 4096 || width != height * 2)
                throw new InvalidDataException("Для заставки нужен PNG с пропорцией 2:1, например 1920 × 960.");
            stream.Position = 0;
            using (var image = Image.FromStream(stream, true, true))
            {
                if (image.RawFormat.Guid != ImageFormat.Png.Guid || image.Width != width || image.Height != height)
                    throw new InvalidDataException("Содержимое PNG не соответствует его заголовку.");
                for (int outputWidth = Math.Min(width, 1920); outputWidth >= 2; outputWidth = (outputWidth / 4) * 2)
                {
                    using (var normalized = new Bitmap(outputWidth, outputWidth / 2, PixelFormat.Format24bppRgb))
                    using (var canvas = Graphics.FromImage(normalized))
                    using (var data = new MemoryStream())
                    {
                        canvas.Clear(Color.Black);
                        canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        canvas.DrawImage(image, new Rectangle(0, 0, normalized.Width, normalized.Height));
                        normalized.Save(data, ImageFormat.Png);
                        if (data.Length <= ResourceCapacity - Marker.Length)
                            return data.ToArray();
                    }
                }
            }
        }
        throw new InvalidDataException("PNG не помещается в запись Qt.");
    }
}
