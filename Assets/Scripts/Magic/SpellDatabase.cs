using System.Collections.Generic;
using UnityEngine;

namespace MageArena.Magic
{
    [CreateAssetMenu(fileName = "SpellDatabase", menuName = "MageArena/Magic/Spell Database")]
    public class SpellDatabase : ScriptableObject
    {
        public ElementMatrixConfig matrixConfig;
        public List<SpellDefinition> spells = new List<SpellDefinition>();

        private Dictionary<string, SpellDefinition> _lookup;

        public void RebuildCache()
        {
            _lookup = new Dictionary<string, SpellDefinition>();
            if (spells == null) return;
            foreach (var spell in spells)
            {
                if (spell != null && !string.IsNullOrEmpty(spell.comboCode))
                {
                    _lookup[spell.comboCode] = spell;
                }
            }
        }

        public SpellDefinition GetSpell(string canonicalComboCode)
        {
            if (string.IsNullOrEmpty(canonicalComboCode)) return null;
            if (_lookup == null)
            {
                RebuildCache();
            }
            return _lookup.TryGetValue(canonicalComboCode, out var def) ? def : null;
        }
    }
}
