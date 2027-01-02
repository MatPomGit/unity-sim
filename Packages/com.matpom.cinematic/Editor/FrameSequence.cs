using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;

namespace MatPom.Cinematic.Editor
{
    public static class FrameSequence
    {
        [Serializable]
        class Frame
        {
            public string name, sha256;
            public long bytes;
        }

        [Serializable]
        class Receipt
        {
            public int schema = 1, frames, width, height, fps;
            public string fingerprint;
            public Frame[] files;
        }

        const string ReceiptName = "receipt.json";
        static readonly Regex FrameNameRegex = new Regex(@"^frame_([0-9]+)\.png$", RegexOptions.Compiled);

        static string HashBytes(SHA256 sha, byte[] bytes)
            => BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();

        static int ReadInt(byte[] b, int offset)
            => (b[offset] << 24) | (b[offset + 1] << 16) | (b[offset + 2] << 8) | b[offset + 3];

        // Validate the cheap sequence structure before allocating any textures.
        static string[] OrderedPaths(string directory, int frames)
        {
            var paths = Directory.GetFiles(directory, "*.png");
            if (paths.Length != frames)
                throw new InvalidDataException("Expected a complete contiguous sequence starting at frame zero.");
            var ordered = new string[frames];
            foreach (var path in paths)
            {
                var name = Path.GetFileName(path);
                var match = FrameNameRegex.Match(name);
                if (!match.Success || !int.TryParse(match.Groups[1].Value, out var index) ||
                    index >= frames || name != $"frame_{index:0000}.png" || ordered[index] != null)
                    throw new InvalidDataException("Unexpected PNG name: " + name);
                ordered[index] = path;
            }
            return ordered;
        }

        static Frame[] Inspect(string directory, int frames, int width, int height, Frame[] expected = null)
        {
            var paths = OrderedPaths(directory, frames);
            var actual = expected == null ? new Frame[frames] : null;
            using var sha = SHA256.Create();
            for (int i = 0; i < paths.Length; i++)
            {
                var path = paths[i];
                var name = Path.GetFileName(path);
                if (expected != null && new FileInfo(path).Length != expected[i].bytes)
                    throw new InvalidDataException("Frame size mismatch: " + name);
                var bytes = File.ReadAllBytes(path);
                if (bytes.Length < 33 || bytes[0] != 137 || bytes[1] != 80 || bytes[2] != 78 ||
                    bytes[3] != 71 || ReadInt(bytes, 16) != width || ReadInt(bytes, 20) != height)
                    throw new InvalidDataException("Invalid PNG or resolution: " + name);
                var hash = HashBytes(sha, bytes);
                // Reject changed bytes before invoking the expensive native image decoder.
                if (expected != null && (bytes.LongLength != expected[i].bytes || hash != expected[i].sha256))
                    throw new InvalidDataException("Frame hash mismatch: " + name);
                var texture = new Texture2D(2, 2);
                try
                {
                    if (!texture.LoadImage(bytes, true) || texture.width != width || texture.height != height)
                        throw new InvalidDataException("Invalid PNG or resolution: " + name);
                    if (actual != null) actual[i] = new Frame { name = name, sha256 = hash, bytes = bytes.LongLength };
                }
                finally { UnityEngine.Object.DestroyImmediate(texture); }
            }
            return actual;
        }

        public static void Seal(string directory, string fingerprint, int frames, int width, int height, int fps)
        {
            if (!ValidParameters(fingerprint, frames, width, height, fps))
                throw new ArgumentException("Invalid sequence parameters.");
            var path = Path.Combine(directory, ReceiptName);
            if (File.Exists(path)) throw new IOException("Attempt already has a receipt.");
            var receipt = new Receipt
            {
                fingerprint = fingerprint, frames = frames, width = width, height = height, fps = fps,
                files = Inspect(directory, frames, width, height)
            };
            // Unique same-directory staging avoids overwriting abandoned or concurrent temp files.
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool ownsTemp = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsTemp = true;
                    using var writer = new StreamWriter(stream);
                    writer.Write(JsonUtility.ToJson(receipt, true));
                }
                // No overwrite: completed attempts remain immutable.
                File.Move(temp, path);
                ownsTemp = false;
            }
            finally
            {
                if (ownsTemp)
                {
                    try { File.Delete(temp); }
                    catch (Exception ex) when (IsVerificationFailure(ex))
                    { Debug.LogWarning("Cannot remove receipt staging file: " + ex.Message); }
                }
            }
        }

        public static (string fingerprint, int frames, int width, int height, int fps, string[] hashes) ReadVerified(string directory)
        {
            var stored = JsonUtility.FromJson<Receipt>(File.ReadAllText(Path.Combine(directory, ReceiptName)));
            if (stored == null || !VerifyReceipt(directory, stored, stored.fingerprint, stored.frames, stored.width, stored.height, stored.fps))
                throw new InvalidDataException("Source sequence failed verification.");
            return (stored.fingerprint, stored.frames, stored.width, stored.height, stored.fps, stored.files.Select(frame => frame.sha256).ToArray());
        }

        public static bool Verify(string directory, string fingerprint, int frames, int width, int height, int fps)
        {
            try
            {
                if (!ValidParameters(fingerprint, frames, width, height, fps)) return false;
                var stored = JsonUtility.FromJson<Receipt>(File.ReadAllText(Path.Combine(directory, ReceiptName)));
                return VerifyReceipt(directory, stored, fingerprint, frames, width, height, fps);
            }
            catch (Exception ex) when (IsVerificationFailure(ex)) { return false; }
        }

        // Verify exactly the receipt snapshot supplied by the caller.
        static bool VerifyReceipt(string directory, Receipt stored, string fingerprint, int frames, int width, int height, int fps)
        {
            try
            {
                if (!ValidParameters(fingerprint, frames, width, height, fps)) return false;
                if (stored == null || stored.schema != 1 || stored.fingerprint != fingerprint ||
                    stored.frames != frames || stored.width != width || stored.height != height || stored.fps != fps ||
                    stored.files == null || stored.files.Length != frames) return false;
                // Validate all receipt entries before touching any image data.
                for (int i = 0; i < frames; i++)
                {
                    var entry = stored.files[i];
                    if (entry == null || entry.name != $"frame_{i:0000}.png" || entry.bytes < 33 ||
                        string.IsNullOrEmpty(entry.sha256) || entry.sha256.Length != 64 ||
                        entry.sha256.Any(c => !(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')))
                        return false;
                }
                Inspect(directory, frames, width, height, stored.files);
                return true;
            }
            catch (Exception ex) when (IsVerificationFailure(ex)) { return false; }
        }

        static bool ValidParameters(string fingerprint, int frames, int width, int height, int fps)
            => frames >= 1 && width >= 1 && height >= 1 && fps >= 1 && fps <= 120 && !string.IsNullOrEmpty(fingerprint);

        static bool IsVerificationFailure(Exception ex)
            => ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException ||
               ex is UnauthorizedAccessException || ex is UnityException;
    }
}
