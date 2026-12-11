using System;
using System.Collections.Generic;
using System.Text;

namespace MageArena.Magic
{
    /// <summary>
    /// Invoker-style FIFO 3-slot elemental buffer whose canonical combo code is order-independent.
    /// Produces exactly 19 unique valid combos: 3 singles + 6 pairs + 10 triples.
    /// </summary>
    public class ElementalComboBuffer
    {
        public const int MaxSlots = 3;
        private readonly List<ElementType> _slots = new List<ElementType>(MaxSlots);

        public IReadOnlyList<ElementType> Slots => _slots;
        public int Count => _slots.Count;
        public bool HasCombo => _slots.Count > 0;

        public event Action OnChanged;

        public void AddElement(ElementType element)
        {
            if (_slots.Count >= MaxSlots)
            {
                _slots.RemoveAt(0);
            }
            _slots.Add(element);
            OnChanged?.Invoke();
        }

        public void Clear()
        {
            if (_slots.Count == 0) return;
            _slots.Clear();
            OnChanged?.Invoke();
        }

        /// <summary>
        /// Returns sorted numeric code: e.g. [Storm, Water] -> "12", [Flame, Water, Storm] -> "123".
        /// </summary>
        public string GetCanonicalCode()
        {
            if (_slots.Count == 0) return string.Empty;
            int[] arr = new int[_slots.Count];
            for (int i = 0; i < _slots.Count; i++)
            {
                arr[i] = (int)_slots[i];
            }
            Array.Sort(arr);

            var sb = new StringBuilder(arr.Length);
            for (int i = 0; i < arr.Length; i++)
            {
                sb.Append(arr[i]);
            }
            return sb.ToString();
        }
    }
}
