# Entity Material

Sprites and ancillas can render their existing native or custom artwork through a non-destructive material without altering a shared palette, source sheet, world tiles, or an actor's behavior. Native rendering captures the actor's own OAM pieces and decodes them using its assigned graphics bank. Same-priority, same-blend body pieces are composed into a cached transparent surface when possible; mixed layer priorities retain the native piece order. Custom and borrowed looks enter the same material pass.

In Enemy Studio, duplicate an enemy and adjust the Entity material card. The live comparison uses the same color transform as the runtime. Existing projects default to their original rendering.

```csharp
enemy.Material = new EntityMaterial {
    Opacity = 55, Hue = 120, Saturation = -25, Contrast = 15,
    Effect = EntityPixelEffect.Pulse, Strength = 40
};
enemy.Material = null; // inherit its type's material (normally none)
Game.Enemies[EnemyId.Octorok].Material = new EntityMaterial { Opacity = 75 };
```

All values are absolute, not cumulative. Hue is -360 to 360 degrees, opacity is 0 to 100 percent, color adjustments -100 to 100 percent, and strength 0 to 100 percent. Effects: None, Pulse, Spectral, Silhouette. They affect only occupied pixels; the original PNG alpha and native shadow are preserved independently. The optional expression shader accepts rgb(r, g, b) (or vec3), arithmetic, min/max, clamp, mix, sin, cos, abs, and time (0–1 repeating). It is bounded and never executes arbitrary code. Example: rgb(b, g, r). Each event page has an independent material override, including neutral material to suppress an inherited effect; uncheck Override to inherit. Scene, HUD and Link rendering are separate rendering systems. The event command Set enemy pixel material supports temporary material changes and restores the previous material with opacity -1.

The pictures are sourced from the player's installed game or creator-supplied artwork; nothing is redistributed in the engine.
