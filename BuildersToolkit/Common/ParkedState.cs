using VRage.Game.ModAPI;

namespace BuildersToolkit.Common
{
    /// <summary>
    /// The part of parking every machine does: hiding the character. The server also fills its stats and restores
    /// them on release (<c>CharacterParking</c>); its owner's client keeps it on the editor's camera (<c>NoClip</c>).
    /// </summary>
    public static class ParkedState
    {
        /// <summary>Each frame: the game shows the character again whenever it updates it.</summary>
        public static void Hold(IMyCharacter character)
        {
            if (character.Visible)
                character.Visible = false;
        }

        public static void Release(IMyCharacter character)
        {
            if (!character.MarkedForClose)
                character.Visible = true;
        }
    }
}
