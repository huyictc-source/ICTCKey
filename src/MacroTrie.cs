using System;
using System.Collections.Generic;

namespace ICTCKey
{
    // Cấu trúc cây tiền tố (Trie) tra cứu gõ tắt O(L) — < 0.01ms mỗi từ, không cấp phát bộ nhớ khi tra.
    internal sealed class MacroTrie
    {
        private sealed class Node
        {
            public Dictionary<char, Node> Children;
            public string Value;
        }

        private readonly Node root = new Node();
        public int Count { get; private set; }

        public void Rebuild(IDictionary<string, string> macros)
        {
            root.Children = null;
            root.Value = null;
            Count = 0;
            if (macros == null) return;
            foreach (var pair in macros)
            {
                if (String.IsNullOrEmpty(pair.Key) || pair.Value == null) continue;
                Insert(pair.Key, pair.Value);
            }
        }

        private void Insert(string key, string value)
        {
            Node current = root;
            for (int i = 0; i < key.Length; i++)
            {
                char ch = key[i];
                if (current.Children == null) current.Children = new Dictionary<char, Node>(4);
                Node next;
                if (!current.Children.TryGetValue(ch, out next))
                {
                    next = new Node();
                    current.Children[ch] = next;
                }
                current = next;
            }
            if (current.Value == null) Count++;
            current.Value = value;
        }

        public bool TryGet(string key, out string value)
        {
            value = null;
            if (String.IsNullOrEmpty(key) || root.Children == null) return false;
            Node current = root;
            for (int i = 0; i < key.Length; i++)
            {
                if (current.Children == null || !current.Children.TryGetValue(key[i], out current))
                    return false;
            }
            value = current.Value;
            return value != null;
        }

        public bool HasPrefix(string prefix)
        {
            if (String.IsNullOrEmpty(prefix) || root.Children == null) return false;
            Node current = root;
            for (int i = 0; i < prefix.Length; i++)
            {
                if (current.Children == null || !current.Children.TryGetValue(prefix[i], out current))
                    return false;
            }
            return true;
        }
    }
}
