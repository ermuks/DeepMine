namespace DeepMine
{
    /// <summary>Korean particle selection by final consonant (batchim) so templates read naturally: 피자가 / 햄버거를 / 맥주랑.</summary>
    public static class KoreanText
    {
        public static bool HasBatchim(string word, out bool isRieul)
        {
            isRieul = false;
            if (string.IsNullOrEmpty(word))
            { return false; }
            char c = word[word.Length - 1];
            if (c >= 0xAC00 && c <= 0xD7A3)
            {
                int jong = (c - 0xAC00) % 28;
                isRieul = jong == 8;
                return jong != 0;
            }
            if (char.IsDigit(c))
            { return c == '0' || c == '1' || c == '3' || c == '6' || c == '7' || c == '8'; }
            return false;
        }

        /// <summary>pair like "이/가", "을/를", "은/는", "과/와", "아/야", "이랑/랑", "으로/로", "이나/나", "이에요/예요".</summary>
        public static string Attach(string word, string pair)
        {
            if (string.IsNullOrEmpty(pair))
            { return word; }
            int slash = pair.IndexOf('/');
            if (slash < 0)
            { return word + pair; }
            string withBatchim = pair.Substring(0, slash);
            string without = pair.Substring(slash + 1);
            bool rieul;
            bool has = HasBatchim(word, out rieul);
            if (withBatchim == "으로" && rieul)
            { return word + without; }
            return word + (has ? withBatchim : without);
        }
    }
}
