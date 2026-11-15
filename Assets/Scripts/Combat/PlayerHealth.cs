/// <summary>
/// The player's health. All logic (damage, I-frames, death) lives in <see cref="Health"/>;
/// this type exists so enemies, UI and the controller can find the player's health specifically.
/// </summary>
public class PlayerHealth : Health
{
}
