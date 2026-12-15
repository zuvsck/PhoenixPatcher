using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PhoenixPatcher.Core
{
    internal sealed class GatePatchResult
    {
        public long DecisionRva;
        public long DecisionVa;
        public bool AlreadyPatched;
        public byte[] OriginalBytes;
        public string Note;
    }

    /// <summary>
    /// Removes the Phoenix "No Access" overlay by forcing the access-decision
    /// lookup to report "allowed".
    ///
    /// The decision function is found by structure rather than by address: the
    /// analytics literal, the lea that loads it, then the function called twice
    /// from that window that also begins a real function in .pdata. A hardcoded
    /// address would be stale after the next build; the structure survives one.
    /// </summary>
    internal static class AccessGatePatcher
    {
        private static readonly byte[] Anchor =
            Encoding.ASCII.GetBytes("desktop_access_gate_blocked");

        private static readonly byte[] Patched =
            { 0xB8, 0x02, 0x00, 0x00, 0x00, 0xC3, 0x90, 0x90 };

        // push rbp; push rsi; push rdi; push rbx; sub rsp, imm8
        private static readonly byte[] ExpectedPrologue =
            { 0x55, 0x56, 0x57, 0x53, 0x48, 0x83, 0xEC };

        private const int WindowBack = 160;
        private const int WindowForward = 24;
        private const int MaxHelperSize = 512;

        public static GatePatchResult Inspect(string exePath, bool apply)
        {
            using (PeImage image = PeImage.Open(exePath))
            {
                SectionInfo text = image.FindSection(".text");
                if (text == null) throw new InvalidOperationException(".text section missing");

                long textStart = text.RawPointer;
                long textLength = Math.Min(text.RawSize, text.VirtualSize);
                long textEnd = Math.Min(image.Data.Length, textStart + textLength);
                long textRva = text.VirtualAddress;

                long anchorVa = FindAnchor(image);
                long refVa = FindLeaReference(image, textStart, textEnd, textRva, anchorVa);
                long refRva = refVa - image.ImageBase;

                long decisionRva = FindDecisionFunction(image, textStart, textEnd, textRva, refRva);
                if (decisionRva < 0)
                    throw new InvalidOperationException(
                        "decision function not found: this build does not match the expected signature");

                long offset = image.RvaToOffset(decisionRva);
                if (offset < 0)
                    throw new InvalidOperationException("decision function outside the file data");

                byte[] current = image.ReadBytes(offset, Patched.Length);
                var result = new GatePatchResult
                {
                    DecisionRva = decisionRva,
                    DecisionVa = image.ImageBase + decisionRva,
                };

                if (current.SequenceEqual(Patched))
                {
                    result.AlreadyPatched = true;
                    result.OriginalBytes = current;
                    result.Note = "bypass already applied";
                    return result;
                }

                for (int i = 0; i < ExpectedPrologue.Length; i++)
                {
                    if (current[i] == ExpectedPrologue[i]) continue;
                    throw new InvalidOperationException(
                        "unexpected prologue at 0x" + result.DecisionVa.ToString("x") +
                        " (" + Hex(current) + "); aborting without touching the file");
                }

                result.OriginalBytes = current;
                if (apply)
                {
                    image.PatchAt(offset, Patched);
                    result.Note = "bypass applied at 0x" + result.DecisionVa.ToString("x");
                }
                else
                {
                    result.Note = "bypass absent (patchable)";
                }
                return result;
            }
        }

        public static void Restore(string exePath, long decisionRva, byte[] original)
        {
            if (original == null || original.Length != Patched.Length)
                throw new ArgumentException("invalid original bytes", nameof(original));
            using (PeImage image = PeImage.Open(exePath))
            {
                long offset = image.RvaToOffset(decisionRva);
                if (offset < 0) throw new InvalidOperationException("function outside the file data");
                byte[] current = image.ReadBytes(offset, Patched.Length);
                if (current.SequenceEqual(original)) return;
                image.PatchAt(offset, original);
            }
        }

        private static long FindAnchor(PeImage image)
        {
            List<long> hits = image.FindAll(Anchor).Take(4).ToList();
            if (hits.Count == 0)
                throw new InvalidOperationException(
                    "anchor literal missing: this executable is not a recognized Phoenix build");
            long rva = image.OffsetToRva(hits[0]);
            if (rva < 0) throw new InvalidOperationException("anchor outside any section");
            return image.ImageBase + rva;
        }

        /// <summary>
        /// Finds the RIP-relative lea that materialises the anchor literal. The
        /// instruction is REX.W + opcode + ModRM(mod=00, rm=101) + disp32, so the
        /// target is the address just past the instruction plus disp32.
        /// </summary>
        private static long FindLeaReference(
            PeImage image, long textStart, long textEnd, long textRva, long targetVa)
        {
            byte[] d = image.Data;
            long end = Math.Min(textEnd, d.Length - 8);
            for (long i = textStart; i < end; i++)
            {
                byte b = d[i];
                if (b != 0x48 && b != 0x49 && b != 0x4C && b != 0x4D) continue;
                if ((d[i + 2] & 0xC7) != 0x05) continue;
                long insnVa = image.ImageBase + (i - textStart) + textRva;
                int disp = PeImage.I32(d, (int)(i + 3));
                if (insnVa + 7 + disp != targetVa) continue;
                return insnVa;
            }
            throw new InvalidOperationException("reference to the anchor literal not found");
        }

        /// <summary>
        /// The gate decision is a getter that returns the access enum by value,
        /// and every consumer compares that value with 2 (allowed). In some
        /// builds the comparison sits right after the call; in others the call
        /// moved into a small helper that does the comparing itself, which is
        /// what broke the earlier "called twice" rule on 2.0.101321.
        ///
        /// The by-value getter is the only safe patch target. The neighbouring
        /// getter returns a pointer and its caller reads the decision from
        /// [rax+0x40]; writing 2 into eax there would dereference 0x42.
        /// </summary>
        private static long FindDecisionFunction(
            PeImage image, long textStart, long textEnd, long textRva, long refRva)
        {
            long textStop = textRva + (textEnd - textStart);
            long hostStart, hostEnd;
            if (!image.TryFindContainingFunction(refRva, out hostStart, out hostEnd))
            {
                hostStart = Math.Max(textRva, refRva - WindowBack);
                hostEnd = refRva + WindowForward;
            }
            hostStart = Math.Max(hostStart, textRva);
            hostEnd = Math.Min(hostEnd, textStop);

            long direct = ScanForComparedCall(image, textStart, textRva, hostStart, hostEnd);
            if (direct >= 0) return direct;

            foreach (long callee in CallTargets(image, textStart, textRva, hostStart, hostEnd))
            {
                long innerStart, innerEnd;
                if (!image.TryGetFunctionSpan(callee, out innerStart, out innerEnd)) continue;
                if (innerEnd - innerStart > MaxHelperSize) continue;
                long inner = ScanForComparedCall(image, textStart, textRva, innerStart, innerEnd);
                if (inner >= 0) return inner;
            }

            return MostCalled(image, textStart, textRva, hostStart, hostEnd);
        }

        /// <summary>
        /// The first call in [start, end) whose result is compared with 2 and
        /// whose target looks like the decision getter.
        /// </summary>
        private static long ScanForComparedCall(
            PeImage image, long textStart, long textRva, long start, long end)
        {
            byte[] d = image.Data;
            long limit = Math.Min(end, textRva + (d.Length - textStart));
            for (long rva = start; rva + 5 <= limit; rva++)
            {
                long offset = textStart + (rva - textRva);
                if (offset < 0 || offset + 9 >= d.Length) continue;
                int at = (int)offset;
                if (d[at] != 0xE8) continue;
                long callee = rva + 5 + PeImage.I32(d, at + 1);
                if (!image.IsFunctionStart(callee)) continue;
                if (!ComparesWithTwo(d, at + 5)) continue;
                if (!LooksLikeDecision(image, callee)) continue;
                return callee;
            }
            return -1;
        }

        /// <summary>
        /// cmp al,2 / cmp eax,2 / cmp rax,2, in either encoding.
        /// </summary>
        private static bool ComparesWithTwo(byte[] d, int o)
        {
            if (o + 8 > d.Length) return false;
            if (d[o] == 0x3C) return d[o + 1] == 0x02;
            if (d[o] == 0x83 && d[o + 1] == 0xF8) return d[o + 2] == 0x02;
            if (d[o] == 0x48 && d[o + 1] == 0x83 && d[o + 2] == 0xF8) return d[o + 3] == 0x02;
            if (d[o] == 0x3D) return PeImage.I32(d, o + 1) == 2;
            if (d[o] == 0x48 && d[o + 1] == 0x3D) return PeImage.I32(d, o + 2) == 2;
            return false;
        }

        /// <summary>
        /// A candidate is only worth patching when it already carries the patch
        /// or opens with the prologue the patch is written over.
        /// </summary>
        private static bool LooksLikeDecision(PeImage image, long rva)
        {
            long offset = image.RvaToOffset(rva);
            if (offset < 0 || offset + Patched.Length > image.Data.Length) return false;
            byte[] head = image.ReadBytes(offset, Patched.Length);
            if (head.SequenceEqual(Patched)) return true;
            for (int i = 0; i < ExpectedPrologue.Length; i++)
                if (head[i] != ExpectedPrologue[i]) return false;
            return true;
        }

        private static IEnumerable<long> CallTargets(
            PeImage image, long textStart, long textRva, long start, long end)
        {
            byte[] d = image.Data;
            long limit = Math.Min(end, textRva + (d.Length - textStart));
            var seen = new HashSet<long>();
            for (long rva = start; rva + 5 <= limit; rva++)
            {
                long offset = textStart + (rva - textRva);
                if (offset < 0 || offset + 4 >= d.Length) continue;
                if (d[offset] != 0xE8) continue;
                long callee = rva + 5 + PeImage.I32(d, (int)offset + 1);
                if (!image.IsFunctionStart(callee)) continue;
                if (seen.Add(callee)) yield return callee;
            }
        }

        /// <summary>
        /// Older fallback: the function reached twice from the same body.
        /// </summary>
        private static long MostCalled(
            PeImage image, long textStart, long textRva, long start, long end)
        {
            byte[] d = image.Data;
            long limit = Math.Min(end, textRva + (d.Length - textStart));
            var counts = new Dictionary<long, int>();
            for (long rva = start; rva + 5 <= limit; rva++)
            {
                long offset = textStart + (rva - textRva);
                if (offset < 0 || offset + 4 >= d.Length) continue;
                if (d[offset] != 0xE8) continue;
                long callee = rva + 5 + PeImage.I32(d, (int)offset + 1);
                if (!image.IsFunctionStart(callee)) continue;
                counts.TryGetValue(callee, out int n);
                counts[callee] = n + 1;
            }

            long best = -1;
            int bestCount = 1;
            foreach (KeyValuePair<long, int> pair in counts)
            {
                if (pair.Value > bestCount)
                {
                    best = pair.Key;
                    bestCount = pair.Value;
                }
                else if (pair.Value == bestCount && best >= 0 && pair.Key < best)
                {
                    best = pair.Key;
                }
            }
            return bestCount >= 2 ? best : -1;
        }

        private static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 3);
            foreach (byte b in bytes) sb.Append(b.ToString("x2")).Append(' ');
            return sb.ToString().TrimEnd();
        }
    }
}
