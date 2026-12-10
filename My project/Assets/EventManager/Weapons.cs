using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>One weapon's data (Task 38b): what a shot costs and how it comes out.</summary>
    public class WeaponStats
    {
        public string Name = "";
        /// <summary>The actor template <c>spawn Bullet</c> clones while this weapon is held.</summary>
        public string Bullet = "Bullet";
        public double Damage = 10;
        /// <summary>Seconds between shots; the sheet enforces it with <c>when every</c>.</summary>
        public double FireRate = 0.25;
        public double Spread;
        public double Multiplier = 1;
        /// <summary>Seconds a <c>reload</c> takes.</summary>
        public double Reload = 1.5;
        public string Sound = "";
        public string Smoke = "";
        public double AmmoPerShot = 1;
        /// <summary>Ammo a fresh actor starts with when nothing has set the count yet.</summary>
        public double Ammo = 12;
        // ---- how the projectile behaves (copied onto each bullet at spawn) ----
        /// <summary>Projectile speed in metres/second (the port's unit — Flax used cm/s).</summary>
        public double Speed = 4;
        /// <summary>Knockback strength applied to a victim (metres on a `push`).</summary>
        public double Knockback = 1;
        /// <summary>Projectile lifetime in seconds (0 = the sheet's own default).</summary>
        public double Life = 3;
        /// <summary>Blast radius in metres for an <c>Explosive</c> projectile.</summary>
        public double Blast;
        /// <summary>The projectile reflects off walls instead of dying.</summary>
        public bool Bounce;
        /// <summary>The projectile explodes where it stops (wall or victim).</summary>
        public bool Explosive;
        /// <summary>The projectile passes through a victim instead of stopping at it.</summary>
        public bool Pierce;
    }

    /// <summary>
    /// Weapon definitions (Task 38b), ported from Flax <c>Runtime/Weapons.cs</c>.
    ///
    /// A weapon is a bundle of numbers and names. <c>set weapon to "Pistol"</c> records the actor's
    /// current weapon in <c>my Weapon</c>; the ammo count lives in that actor's own
    /// <c>&lt;Weapon&gt;Ammo</c> variable (so two players can hold the same pistol with different
    /// counts), and <c>spawn Bullet</c> clones the current weapon's bullet type.
    ///
    /// The stats stay data: a global variable named <c>&lt;Weapon&gt;&lt;Field&gt;</c> — for
    /// example <c>PistolReload</c>, set in <c>WeaponData.events</c> — overrides the built-in values
    /// through the shared <see cref="DataTable"/>, and a weapon that exists only as such variables
    /// is a valid weapon.
    ///
    /// Distances are the port's metres, not Flax centimetres: a pistol bullet is 4 m/s and a rocket
    /// blast 3.2 m, which is how the rest of the port's sheets state distance and speed.
    /// </summary>
    public static class WeaponData
    {
        /// <summary>The actor variable holding the current weapon's name (<c>my Weapon</c>).</summary>
        public const string CurrentWeaponVariable = "Weapon";

        /// <summary>Reload length used when the acting sheet has no resolvable weapon. The reload
        /// itself is an ordinary named timer in <see cref="Cooldowns"/>.</summary>
        public const double DefaultReload = 1.5;

        /// <summary>
        /// Every field a weapon has, in matching order — <c>AmmoPerShot</c> must stay ahead of
        /// <c>Ammo</c> so <c>FlamerAmmoPerShot</c> does not split as row <c>FlamerAmmoPerSh</c>.
        /// </summary>
        public static readonly string[] FieldNames =
        {
            "Bullet", "Damage", "FireRate", "Spread", "Multiplier", "Reload", "Sound", "Smoke",
            "AmmoPerShot", "Ammo",
            "Speed", "Knockback", "Life", "Blast", "Bounce", "Explosive", "Pierce",
        };

        private static readonly Dictionary<string, WeaponStats> Builtins =
            new Dictionary<string, WeaponStats>(StringComparer.OrdinalIgnoreCase)
            {
                {
                    "Pistol", new WeaponStats
                    {
                        Name = "Pistol", Bullet = "Bullet",
                        Damage = 10, FireRate = 0.25, Spread = 0, Multiplier = 1,
                        Reload = 1.2, Sound = "gunshot", Smoke = "muzzle",
                        AmmoPerShot = 1, Ammo = 25,
                        Speed = 4, Knockback = 1, Life = 3, Blast = 0,
                    }
                },
                {
                    "Shotgun", new WeaponStats
                    {
                        Name = "Shotgun", Bullet = "ShotgunPellet",
                        Damage = 6, FireRate = 0.8, Spread = 12, Multiplier = 6,
                        Reload = 2, Sound = "shotgun", Smoke = "muzzle",
                        AmmoPerShot = 1, Ammo = 8,
                        // Six pellets, a wide cone, and short legs: a shotgun is a close-range gun.
                        Speed = 3.6, Knockback = 0.8, Life = 0.8, Blast = 0,
                    }
                },
                {
                    "Uzi", new WeaponStats
                    {
                        Name = "Uzi", Bullet = "UziBullet",
                        Damage = 5, FireRate = 0.08, Spread = 4, Multiplier = 1,
                        Reload = 1, Sound = "uzi", Smoke = "muzzle",
                        AmmoPerShot = 1, Ammo = 40,
                        Speed = 4.6, Knockback = 0.4, Life = 2.2, Blast = 0,
                    }
                },
                {
                    "Rocket", new WeaponStats
                    {
                        Name = "Rocket", Bullet = "Rocket",
                        Damage = 60, FireRate = 1.2, Spread = 0, Multiplier = 1,
                        Reload = 2.5, Sound = "rocket", Smoke = "smoke",
                        AmmoPerShot = 1, Ammo = 4,
                        // Slow, heavy and explosive: walls and victims both get a blast.
                        Speed = 1.8, Knockback = 2, Life = 6, Blast = 3.2,
                        Explosive = true,
                    }
                },
                {
                    "Grenade", new WeaponStats
                    {
                        Name = "Grenade", Bullet = "Grenade",
                        Damage = 50, FireRate = 1.5, Spread = 0, Multiplier = 1,
                        Reload = 2.5, Sound = "throw", Smoke = "smoke",
                        AmmoPerShot = 1, Ammo = 3,
                        Speed = 1.2, Knockback = 2.5, Life = 6, Blast = 4,
                        Explosive = true,
                    }
                },
            };

        /// <summary>
        /// Stats authored in a data file (<c>WeaponData.events</c>), keyed by weapon then field.
        /// Read at load time so a weapon's numbers exist before any actor's `me appears` runs.
        /// </summary>
        private static readonly DataTable Table = new DataTable("WeaponData", FieldNames);

        /// <summary>
        /// Reads <c>&lt;Weapon&gt;&lt;Field&gt;</c> assignments out of a data file, e.g.
        /// <c>when game starts</c> → <c>set PistolReload to 0.6</c>. Called once per load/reload
        /// by the bridge; pass null to forget the previous table.
        /// </summary>
        public static void LoadData(ProgramFile file)
        {
            Table.LoadData(file);
        }

        /// <summary>The names of the built-in weapons, sorted, for warning messages.</summary>
        public static string KnownNames()
        {
            // Built-in defaults plus whatever WeaponData.events defines, so a data-only weapon
            // (the Flamer the Flamer enemy carries) is named in the help too.
            var names = Table.MergeWith(Builtins.Keys);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return string.Join(", ", names);
        }

        /// <summary>
        /// The spelling to store in <c>my Weapon</c>, or null when nothing defines that weapon.
        /// A built-in name wins (any casing); otherwise the weapon must have at least one
        /// <c>&lt;Weapon&gt;&lt;Field&gt;</c> global or data row.
        /// </summary>
        public static string CanonicalFor(EventVariables variables, string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName))
                return null;
            foreach (var pair in Builtins)
                if (string.Equals(pair.Key, weaponName, StringComparison.OrdinalIgnoreCase))
                    return pair.Key;
            return Table.CanonicalFor(variables, weaponName);
        }

        /// <summary>Resolves a weapon's full data (built-in defaults, then the data file, then globals).</summary>
        public static bool TryGet(EventVariables variables, string weaponName, out WeaponStats stats)
        {
            stats = null;
            string canonical = CanonicalFor(variables, weaponName);
            if (canonical == null)
                return false;
            var result = new WeaponStats();
            if (Builtins.TryGetValue(canonical, out WeaponStats builtin))
            {
                // Copied field by field rather than by reference, so a sheet's override never
                // mutates the built-in (two players' guns stay independent).
                result = new WeaponStats
                {
                    Name = builtin.Name,
                    Bullet = builtin.Bullet,
                    Damage = builtin.Damage,
                    FireRate = builtin.FireRate,
                    Spread = builtin.Spread,
                    Multiplier = builtin.Multiplier,
                    Reload = builtin.Reload,
                    Sound = builtin.Sound,
                    Smoke = builtin.Smoke,
                    AmmoPerShot = builtin.AmmoPerShot,
                    Ammo = builtin.Ammo,
                    Speed = builtin.Speed,
                    Knockback = builtin.Knockback,
                    Life = builtin.Life,
                    Blast = builtin.Blast,
                    Bounce = builtin.Bounce,
                    Explosive = builtin.Explosive,
                    Pierce = builtin.Pierce,
                };
            }
            result.Name = canonical;
            foreach (string field in FieldNames)
                if (Table.TryRead(variables, canonical, field, out ValueBox value))
                    Apply(result, field, value);
            stats = result;
            return true;
        }

        private static void Apply(WeaponStats stats, string field, ValueBox value)
        {
            switch (field)
            {
                case "Bullet": stats.Bullet = value.AsText(); break;
                case "Damage": stats.Damage = value.AsNumber(); break;
                case "FireRate": stats.FireRate = value.AsNumber(); break;
                case "Spread": stats.Spread = value.AsNumber(); break;
                case "Multiplier": stats.Multiplier = value.AsNumber(); break;
                case "Reload": stats.Reload = value.AsNumber(); break;
                case "Sound": stats.Sound = value.AsText(); break;
                case "Smoke": stats.Smoke = value.AsText(); break;
                case "AmmoPerShot": stats.AmmoPerShot = value.AsNumber(); break;
                case "Ammo": stats.Ammo = value.AsNumber(); break;
                case "Speed": stats.Speed = value.AsNumber(); break;
                case "Knockback": stats.Knockback = value.AsNumber(); break;
                case "Life": stats.Life = value.AsNumber(); break;
                case "Blast": stats.Blast = value.AsNumber(); break;
                case "Bounce": stats.Bounce = value.AsBoolean(); break;
                case "Explosive": stats.Explosive = value.AsBoolean(); break;
                case "Pierce": stats.Pierce = value.AsBoolean(); break;
            }
        }

        /// <summary>
        /// The weapon the acting sheet currently holds, or null when none is set.
        ///
        /// The numbers are the shared, base-only ones: Flax's per-player tech formula
        /// (<c>Player2 PistolDamage</c>) is <see cref="ApplyTech"/>, applied by
        /// <see cref="Effective"/> at the two call sites that need it (38g).
        /// </summary>
        public static WeaponStats ForActor(EventContext context)
        {
            if (context == null || context.Sheet == null)
                return null;
            string name = context.ReadMy(CurrentWeaponVariable).AsText();
            if (string.IsNullOrEmpty(name))
                return null;
            if (!TryGet(context.Sheet.Variables, name, out WeaponStats stats))
                return null;
            return stats;
        }

        /// <summary>
        /// One weapon's numbers with a player's tech on top (38g, Flax <c>WeaponData.Effective</c>):
        /// the numeric fields take <c>base × multiplier + bonus</c>, and the text and flag fields
        /// take a per-player override or the base. A player with no upgrades reads the base
        /// numbers, so a project without tech behaves exactly as before.
        /// </summary>
        public static WeaponStats ApplyTech(WeaponStats baseStats, EventVariables variables, int playerIndex)
        {
            if (baseStats == null || variables == null)
                return baseStats;
            string key = baseStats.Name ?? "";
            var stats = new WeaponStats
            {
                Name = baseStats.Name,
                Bullet = baseStats.Bullet,
                Damage = Tech.Scale(variables, playerIndex, key + "Damage", baseStats.Damage),
                FireRate = Tech.Scale(variables, playerIndex, key + "FireRate", baseStats.FireRate),
                Spread = Tech.Scale(variables, playerIndex, key + "Spread", baseStats.Spread),
                Multiplier = Tech.Scale(variables, playerIndex, key + "Multiplier", baseStats.Multiplier),
                Reload = Tech.Scale(variables, playerIndex, key + "Reload", baseStats.Reload),
                Sound = baseStats.Sound,
                Smoke = baseStats.Smoke,
                AmmoPerShot = Tech.Scale(variables, playerIndex, key + "AmmoPerShot", baseStats.AmmoPerShot),
                Ammo = Tech.Scale(variables, playerIndex, key + "Ammo", baseStats.Ammo),
                Speed = Tech.Scale(variables, playerIndex, key + "Speed", baseStats.Speed),
                Knockback = Tech.Scale(variables, playerIndex, key + "Knockback", baseStats.Knockback),
                Life = Tech.Scale(variables, playerIndex, key + "Life", baseStats.Life),
                Blast = Tech.Scale(variables, playerIndex, key + "Blast", baseStats.Blast),
                Bounce = baseStats.Bounce,
                Explosive = baseStats.Explosive,
                Pierce = baseStats.Pierce,
            };
            // Text and flags cannot be scaled, so a per-player value replaces the field outright.
            if (Tech.TryOverride(variables, playerIndex, key + "Bullet", out ValueBox bullet))
                stats.Bullet = bullet.AsText();
            if (Tech.TryOverride(variables, playerIndex, key + "Sound", out ValueBox sound))
                stats.Sound = sound.AsText();
            if (Tech.TryOverride(variables, playerIndex, key + "Smoke", out ValueBox smoke))
                stats.Smoke = smoke.AsText();
            if (Tech.TryOverride(variables, playerIndex, key + "Bounce", out ValueBox bounce))
                stats.Bounce = bounce.AsBoolean();
            if (Tech.TryOverride(variables, playerIndex, key + "Explosive", out ValueBox explosive))
                stats.Explosive = explosive.AsBoolean();
            if (Tech.TryOverride(variables, playerIndex, key + "Pierce", out ValueBox pierce))
                stats.Pierce = pierce.AsBoolean();
            return stats;
        }

        /// <summary>
        /// The weapon the acting sheet holds with its player's tech applied — what `spawn Bullet`
        /// and `reload` read (38g). <see cref="ForActor"/> stays base-only, so data reads and the
        /// unknown-weapon help do not change.
        /// </summary>
        public static WeaponStats Effective(EventContext context)
        {
            WeaponStats baseStats = ForActor(context);
            if (baseStats == null || context.Sheet == null)
                return baseStats;
            return ApplyTech(baseStats, context.Sheet.Variables, Tech.PlayerIndexOf(context));
        }

        /// <summary>The actor variable holding one weapon's ammo count (<c>PistolAmmo</c>).</summary>
        public static string AmmoVariable(string weaponName)
        {
            return (weaponName ?? "") + "Ammo";
        }

        /// <summary>
        /// The actor's ammo for a weapon: its own count when one was written, otherwise the
        /// weapon's starting ammo from the data. Never negative.
        /// </summary>
        public static double ReadAmmo(EventContext context, string weaponName)
        {
            if (context == null || context.Sheet == null || context.Me == null || string.IsNullOrEmpty(weaponName))
                return 0;
            EventVariables variables = context.Sheet.Variables;
            string variable = AmmoVariable(weaponName);
            if (variables.HasLocal(context.Me, variable))
            {
                double held = variables.GetLocal(context.Me, variable).AsNumber();
                return held < 0 ? 0 : held;
            }
            return TryGet(variables, weaponName, out WeaponStats stats) ? stats.Ammo : 0;
        }

        /// <summary>Writes one weapon's ammo count on the acting actor, clamped at 0.</summary>
        public static void WriteAmmo(EventContext context, string weaponName, double amount)
        {
            if (context == null || context.Sheet == null || context.Me == null || string.IsNullOrEmpty(weaponName))
                return;
            context.Sheet.Variables.SetLocal(context.Me, AmmoVariable(weaponName),
                ValueBox.OfNumber(amount < 0 ? 0 : amount));
        }
    }

    /// <summary>
    /// The geometry behind weapon variants: how a spray of pellets fans out, and how a projectile
    /// leaves a wall it hit.
    ///
    /// Kept free of engine types so both are plain arithmetic — the runtime only turns these angles
    /// into rotations and the surface normal into an argument.
    /// </summary>
    public static class BulletMath
    {
        /// <summary>
        /// The yaw offsets (degrees) for one shot: <paramref name="count"/> pellets spread evenly
        /// across <paramref name="spreadDegrees"/>, centred on the aim. One pellet (or no spread)
        /// keeps the exact heading, so a pistol is as accurate as it looks.
        /// </summary>
        public static double[] SpreadAngles(double spreadDegrees, int count)
        {
            if (count < 1)
                count = 1;
            var angles = new double[count];
            if (count == 1 || spreadDegrees <= 0)
                return angles;
            double step = spreadDegrees / (count - 1);
            double start = -spreadDegrees / 2;
            for (int i = 0; i < count; i++)
                angles[i] = start + step * i;
            return angles;
        }

        /// <summary>
        /// Reflects a flat (XZ) travel direction off a surface normal. Both are unnormalized on
        /// input; the result is a unit vector. A head-on hit (normal opposite the travel)
        /// reverses the direction, and a 45° graze leaves at the mirrored angle.
        /// </summary>
        public static void Reflect(double dirX, double dirZ, double normalX, double normalZ,
            out double outX, out double outZ)
        {
            double length = Math.Sqrt(dirX * dirX + dirZ * dirZ);
            if (length < 1e-6)
            {
                outX = 0;
                outZ = 1;
                return;
            }
            double dx = dirX / length;
            double dz = dirZ / length;
            double nLength = Math.Sqrt(normalX * normalX + normalZ * normalZ);
            if (nLength < 1e-6)
            {
                outX = -dx;
                outZ = -dz;
                return;
            }
            double nx = normalX / nLength;
            double nz = normalZ / nLength;
            double dot = dx * nx + dz * nz;
            double rx = dx - 2 * dot * nx;
            double rz = dz - 2 * dot * nz;
            // A degenerate reflection (numerical noise straight into the wall) flips instead.
            if (Math.Abs(rx) < 1e-6 && Math.Abs(rz) < 1e-6)
            {
                rx = -dx;
                rz = -dz;
            }
            double outLength = Math.Sqrt(rx * rx + rz * rz);
            if (outLength < 1e-6)
            {
                outX = -dx;
                outZ = -dz;
                return;
            }
            outX = rx / outLength;
            outZ = rz / outLength;
        }

        /// <summary>True when a flat offset is inside a blast radius (negative radius = no blast).</summary>
        public static bool WithinBlast(double offsetX, double offsetZ, double radius)
        {
            if (radius <= 0)
                return false;
            return offsetX * offsetX + offsetZ * offsetZ <= radius * radius;
        }
    }
}
