using System.Collections.Generic;

namespace Machina.Combat
{
    public sealed class ComboDefinition
    {
        public readonly string Name;
        public readonly AttackKind[] Sequence;

        public ComboDefinition(string name, params AttackKind[] sequence)
        {
            Name = name;
            Sequence = sequence;
        }
    }

    /// <summary>
    /// A character's list of light/heavy chains. The last attack of a chain is the finisher;
    /// it gets the bonus only when every earlier attack in the chain landed (GDD, Combo/Movesets).
    /// </summary>
    public sealed class ComboBook
    {
        public const int MaxChainLength = 8;

        readonly List<ComboDefinition> combos = new List<ComboDefinition>();

        public IReadOnlyList<ComboDefinition> Combos { get { return combos; } }

        public ComboBook Add(ComboDefinition combo)
        {
            combos.Add(combo);
            return this;
        }

        /// <summary>
        /// Il Leone's prototype moveset: the GDD's LLH chain. The GDD also lists a 4-hit light
        /// chain, a 4-hit heavy chain, Charge and Vitruvian Charge; each chain is one more Add().
        /// </summary>
        public static ComboBook IlLeone()
        {
            return new ComboBook()
                .Add(new ComboDefinition("LLH", AttackKind.Light, AttackKind.Light, AttackKind.Heavy));
        }

        /// <summary>True if the first <paramref name="length"/> attacks are the start of (or equal to) some combo.</summary>
        public bool IsPrefix(AttackKind[] chain, int length)
        {
            for (int i = 0; i < combos.Count; i++)
                if (Matches(combos[i], chain, length, false)) return true;
            return false;
        }

        /// <summary>The combo this chain completes exactly, or null.</summary>
        public ComboDefinition Completed(AttackKind[] chain, int length)
        {
            for (int i = 0; i < combos.Count; i++)
                if (Matches(combos[i], chain, length, true)) return combos[i];
            return null;
        }

        static bool Matches(ComboDefinition combo, AttackKind[] chain, int length, bool exact)
        {
            if (length == 0 || length > combo.Sequence.Length) return false;
            if (exact && length != combo.Sequence.Length) return false;
            for (int i = 0; i < length; i++)
                if (combo.Sequence[i] != chain[i]) return false;
            return true;
        }
    }
}
