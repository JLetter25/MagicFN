using System.Linq;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// The two halves of a Room. Only the unlocked ones exist on the battlefield, and the other one can be unlocked for its
    /// mana cost. That is a special action, which nobody can respond to.
    /// </summary>
    internal static class Doors
    {
        /// <summary>The ability with which the controller of a Room unlocks one of its halves.</summary>
        public static ActivatedAbility CreateKey(string name, string manaCost, int half)
        {
            var text = $"Unlock {name}.";
            return new ActivatedAbility(text, Cost.OfMana(manaCost), new Mode(text, new Act(c => c.Game.UnlockDoor(c.Source.InstanceId, half))))
            {
                IsSorcerySpeed = true, IsSpecialAction = true, IsUnlock = true
            };
        }

        /// <summary>The same half without the key of the other one, for when both are open.</summary>
        public static CardBehavior WithoutDoors(CardBehavior half)
        {
            var open = half.With(new CardBehavior());
            open.Activated.RemoveAll(a => a.IsUnlock);
            return open;
        }

        /// <summary>A Room with both halves locked has nothing but two keys.</summary>
        public static CardBehavior CreateLocked(CardCharacteristics left, CardCharacteristics right)
        {
            var locked = new CardBehavior();
            locked.Activated.AddRange(new[] { left, right }.Select((face, i) => CreateKey(face.Name, face.ManaCost.Text, i)));
            return locked;
        }
    }
}
