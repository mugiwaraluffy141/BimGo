using BimGo.Clashes;

namespace BimGo.Game
{
    /// <summary>Shared key-map guards for resolving stored clash references against scene elements.</summary>
    internal static class ClashElementLookup
    {
        public static void Add(Dictionary<string, int> elementsByKey, string key, int element)
        {
            if (!string.IsNullOrEmpty(key)) { elementsByKey.TryAdd(key, element); }
        }

        public static bool TryResolve(Dictionary<string, int> elementsByKey, ClashElementRef reference, out int element)
        {
            element = -1;
            return reference != null && !string.IsNullOrEmpty(reference.Key)
                && elementsByKey.TryGetValue(reference.Key, out element);
        }
    }
}
