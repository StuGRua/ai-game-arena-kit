using _Code.Characters;

namespace Ninah.Native;

internal static class PersonIdentity {
    public static string? Observe(PersonRegistry people, CharacterSOData? character) {
        if (character == null || character.CharacterType is ECharacterType.Empty or ECharacterType.Player or ECharacterType.TV or ECharacterType.Phone)
            return null;
        return people.Encounter((int)character.CharacterType);
    }
}
