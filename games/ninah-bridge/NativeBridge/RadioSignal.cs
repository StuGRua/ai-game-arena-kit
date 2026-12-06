using System;

namespace Ninah.Native;

internal static class RadioSignal {
    public static float Stability(string? first, string? second, string? third) {
        if (first == null || second == null || third == null || first.Length != second.Length || first.Length != third.Length) return -1;
        int total = 0, matches = 0;
        for (int i = 0; i < first.Length; i++) {
            bool same = first[i] == second[i] && first[i] == third[i];
            // Only invariant punctuation is excluded. A random punctuation replacement is still noise.
            if (same && (char.IsWhiteSpace(first[i]) || char.IsPunctuation(first[i]))) continue;
            total++;
            if (same) matches++;
        }
        return total >= 6 ? (float)matches / total : -1;
    }
}
