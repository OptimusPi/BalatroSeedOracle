namespace BalatroSeedOracle.Constants;

/// <summary>
/// UI constants to eliminate magic numbers and hardcoded values throughout the application
/// </summary>
public static class UIConstants
{
    public const double AnimationFrameRateMs = 16.67; // 60 FPS standard

    public const int BounceAnimationDurationMs = 340; // Modal slide-up settle (Balatro ~0.25-0.35s)
    public const int GravityAnimationDurationMs = 260; // Modal slide-out
    public const double JuiceDurationSeconds = 0.4; // Juice duration in seconds for math (Balatro: 0.4s exact!)

    public const double CardJuiceScaleFactor = 0.05; // EXACT Balatro hover juice (card.lua:4307 uses 0.05, 0.03)
    public const double CardJuiceRotationFactor = 0.6; // EXACT Balatro default (moveable.lua:260: 0.6*amount)

    // Balatro card animation multipliers (unitless)
    public const double CardAmbientTiltMultiplier = 0.2; // From card.lua - idle breathing strength

    // Physics Constants - EXACT Balatro values from moveable.lua:272-273
    // These are ANGULAR VELOCITIES (rad/s)! sin(50.8*t) creates ~8Hz oscillation
    public const double JuiceBounceFrequency = 50.8; // EXACT Balatro (moveable.lua:272)
    public const double JuiceWobbleFrequency = 40.8; // EXACT Balatro (moveable.lua:273)

    // Opacity Values
    public const double FullOpacity = 1.0;

    // Balatro slides its overlay up from ~10 game-units below center. Scaled to a modest px
    // offset so the entrance reads as a slide (not a fly-in from off-screen). No opacity fade.
    public const double ModalSlideOffset = 48; // Modal starts this far below rest, slides up to 0
    public const double ModalExitOffset = 60; // Modal slides down this far when leaving
}
