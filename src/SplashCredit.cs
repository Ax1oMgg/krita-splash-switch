using System;
using System.IO;
using System.Text;

internal static partial class SplashSwitch
{
    private const string CreditLibrary = "libkritaui.dll";
    private const int CreditLibraryLength = 13962456;
    private const string OriginalCreditHash = "e778bd99b958f2c025503943caf3031793959aa30bdbd3987a92607fb6f8024d";
    private const string MaskedCreditHash = "dd44a0b09a0805a316ec35ee78b27f73463aeda8e8ecc16f614c6cb9ec8d31a8";
    private const int MaxCreditLength = 120;
    private const int BuildIdVirtualSizeField = 472;
    private const int CreditInitializerOffset = 1992601;
    private const int SkipTranslationOffset = 1992682;
    private const int CreditDataOffset = 10156608;
    private const int CreditDataCapacity = 448;
    private static readonly byte[] CreditMarker = Encoding.ASCII.GetBytes("KritaSplashCredit-v1");
    private static readonly byte[] BuildIdVirtualSize = BitConverter.GetBytes(512);

    // Inside KisSplashScreen::getImageSource, initialize the original local QString
    // from static storage, then continue with the original background resource.
    private static readonly byte[] CreditInitializer =
        {0x48, 0x8d, 0x05, 0xa0, 0x9c, 0x7c, 0x00, 0x48, 0x89, 0x44, 0x24, 0x30, 0xe9, 0x2b, 0x00, 0x00, 0x00};
    private static readonly byte[] SkipTranslation = {0xe9, 0xa4, 0x00, 0x00, 0x00, 0x90};
    private static readonly UTF8Encoding CreditEncoding = new UTF8Encoding(false, true);
    private static readonly string CreditFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "splash-credit.txt");

    private static string ReadCredit()
    {
        if (!File.Exists(CreditFile))
            return "";
        using (var stream = new FileStream(CreditFile, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length > 1024)
                throw new InvalidDataException("Файл подписи слишком большой.");
            using (var reader = new StreamReader(stream, CreditEncoding, false))
            {
                string text = reader.ReadToEnd();
                ValidateCredit(text);
                return text;
            }
        }
    }

    private static void WriteCredit(string text)
    {
        ValidateCredit(text);
        string stage = CreditFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(stage, text, CreditEncoding);
            if (!MoveFileEx(stage, CreditFile, 9))
                throw new IOException("Windows не смогла сохранить текст подписи.");
        }
        finally
        {
            if (File.Exists(stage))
                File.Delete(stage);
        }
    }

    private static string DecodeCreditArgument(string value)
    {
        if (!value.StartsWith("b64:", StringComparison.Ordinal) || value.Length > 648)
            throw new InvalidDataException("Параметр подписи не распознан.");
        string text = CreditEncoding.GetString(Convert.FromBase64String(value.Substring(4)));
        ValidateCredit(text);
        return text;
    }

    private static void ValidateCredit(string text)
    {
        if (text.Length > MaxCreditLength)
            throw new InvalidDataException("Подпись должна умещаться в одной строке (до 120 символов UTF-16).");
        foreach (char character in text)
            if (char.IsControl(character) || character == '\u2028' || character == '\u2029')
                throw new InvalidDataException("Подпись не должна содержать переносы строк или управляющие символы.");
        CreditEncoding.GetByteCount(text);
    }

    private static byte[] BuildCreditPatch(byte[] original, string text)
    {
        if (Hash(original) != OriginalCreditHash)
            throw new InvalidDataException("Библиотека подписи не совпадает с проверенной сборкой.");
        var next = (byte[])original.Clone();

        // The build-id section retains its original content. Expand its virtual size
        // to the existing raw section size and place a Qt 5 static QString in its tail.
        Buffer.BlockCopy(BuildIdVirtualSize, 0, next, BuildIdVirtualSizeField, BuildIdVirtualSize.Length);
        Buffer.BlockCopy(CreditInitializer, 0, next, CreditInitializerOffset, CreditInitializer.Length);
        Buffer.BlockCopy(SkipTranslation, 0, next, SkipTranslationOffset, SkipTranslation.Length);
        byte[] caption = Encoding.Unicode.GetBytes(text);
        using (var writer = new BinaryWriter(new MemoryStream(next)))
        {
            writer.BaseStream.Position = CreditDataOffset;
            writer.Write(-1); // Static refcount: Qt must never free or modify this data.
            writer.Write(caption.Length / 2);
            writer.Write(0L); // No allocation, and the alignment field is zero.
            writer.Write(24L);
            writer.Write(caption);
            writer.Write((ushort)0);
        }
        int marker = CreditDataOffset + CreditDataCapacity - CreditMarker.Length;
        Buffer.BlockCopy(CreditMarker, 0, next, marker, CreditMarker.Length);
        if (!IsCreditPatch(next))
            throw new InvalidDataException("Проверка библиотеки подписи не прошла.");
        return next;
    }

    private static bool IsCreditPatch(byte[] bytes)
    {
        int marker = CreditDataOffset + CreditDataCapacity - CreditMarker.Length;
        if (!HasBytes(bytes, marker, CreditMarker) ||
            !HasBytes(bytes, BuildIdVirtualSizeField, BuildIdVirtualSize) ||
            !HasBytes(bytes, CreditInitializerOffset, CreditInitializer) ||
            !HasBytes(bytes, SkipTranslationOffset, SkipTranslation))
            return false;
        var masked = (byte[])bytes.Clone();
        Array.Clear(masked, BuildIdVirtualSizeField, BuildIdVirtualSize.Length);
        Array.Clear(masked, CreditInitializerOffset, CreditInitializer.Length);
        Array.Clear(masked, SkipTranslationOffset, SkipTranslation.Length);
        Array.Clear(masked, CreditDataOffset, CreditDataCapacity);
        return Hash(masked) == MaskedCreditHash;
    }
}
