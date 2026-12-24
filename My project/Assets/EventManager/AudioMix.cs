using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// Music, volume groups, fades and ducking (Task 31). Port of the source's
    /// <c>Runtime/AudioMix.cs</c>, kept engine-free: it does the arithmetic, and the runtime
    /// (<c>EventRuntime.Audio.cs</c>) owns the one music <c>AudioSource</c> and asks this class
    /// for the volume every tick.
    ///
    /// Volumes are 0–1, in three levels: <see cref="Master"/>, <see cref="Music"/> and
    /// <see cref="Sound"/>. A fade moves <see cref="Music"/> over time; a duck multiplies it for a
    /// while — with a short attack and release — and then restores it. Starting a new track
    /// returns the music level to what <c>set music volume</c> wrote, fading in when it was left
    /// lower: that is the crossfade the menu → level hand-off needs, with no extra word.
    ///
    /// Misty has no mixer asset, so this class is the mixer: the track itself is a looping
    /// <c>AudioSource</c> on a bank actor, and its clip file is loaded at run time with
    /// <c>Resources.LoadAudioClip</c> / <c>AudioSource.clip</c> since Misty 0.5.4 (section 78).
    /// Ported 2026-12-12 for 62g's audio gap.
    /// </summary>
    public class AudioMix
    {
        public const string MusicVariable = "MusicVolume";
        public const string SoundVariable = "SoundVolume";
        public const string MasterVariable = "MasterVolume";

        /// <summary>How long a freshly started track takes to reach the music level.</summary>
        public const double CrossfadeSeconds = 0.35;
        /// <summary>How long a duck takes to reach its depth.</summary>
        public const double DuckAttackSeconds = 0.25;
        /// <summary>How long a duck takes to come back once its <c>for</c> time runs out.</summary>
        public const double DuckReleaseSeconds = 0.5;

        /// <summary>Every channel's ceiling (`set master volume`).</summary>
        public double Master = 1;
        /// <summary>The music channel's current level (`set music volume`, `fade music`).</summary>
        public double Music = 1;
        /// <summary>The one-shot/step/voice channel (`set sound volume`).</summary>
        public double Sound = 1;
        /// <summary>What <c>set music volume</c> wrote. A new track returns to this level.</summary>
        public double MusicSetting = 1;

        /// <summary>The current track name as written in the event, or empty.</summary>
        public string Track = "";
        public bool TrackLooping;
        /// <summary>True while the bridge should be playing <see cref="Track"/>.</summary>
        public bool Playing;
        /// <summary>Seconds into the track, so a scene change resumes instead of restarting.</summary>
        public double Playhead;

        private bool fading;
        private double fadeFrom;
        private double fadeTo;
        private double fadeDuration;
        private double fadeElapsed;

        private double duckAmount;
        private double duckDuration;
        private double duckElapsed;

        public bool Fading => fading;
        public double FadeTarget => fading ? fadeTo : Music;
        public bool Ducking => duckAmount > 0;
        public double DuckDepth => duckAmount;

        public static double Clamp01(double value)
        {
            if (double.IsNaN(value))
                return 0;
            return value < 0 ? 0 : value > 1 ? 1 : value;
        }

        public void SetMasterVolume(double value)
        {
            Master = Clamp01(value);
        }

        /// <summary>
        /// <c>play music random from "a, b, c"</c>: the quoted list split into track names. Each
        /// part is trimmed and empty parts are dropped, so a trailing comma is harmless.
        /// </summary>
        public static List<string> SplitChoices(string list)
        {
            var choices = new List<string>();
            if (string.IsNullOrEmpty(list))
                return choices;
            foreach (string part in list.Split(','))
            {
                string name = part.Trim();
                if (name.Length > 0)
                    choices.Add(name);
            }
            return choices;
        }

        /// <summary>The track a roll picks out of the list; a roll of 1 lands on the last choice
        /// instead of falling off the end.</summary>
        public static string PickChoice(IReadOnlyList<string> choices, double roll)
        {
            if (choices == null || choices.Count == 0)
                return "";
            if (double.IsNaN(roll) || roll < 0)
                roll = 0;
            if (roll > 1)
                roll = 1;
            int index = (int)(roll * choices.Count);
            if (index >= choices.Count)
                index = choices.Count - 1;
            return choices[index] ?? "";
        }

        public void SetSoundVolume(double value)
        {
            Sound = Clamp01(value);
        }

        /// <summary>`set music volume to &lt;n&gt;`: the level, set at once. Also the level a new
        /// track fades back to after a fade-out.</summary>
        public void SetMusicVolume(double value)
        {
            Music = MusicSetting = Clamp01(value);
            fading = false;
        }

        /// <summary>`fade music to &lt;n&gt; in &lt;s&gt;`. A fade to 0 is the fade-out idiom and
        /// keeps the music setting; any other target becomes the new setting. A zero duration is
        /// an instant set.</summary>
        public void FadeMusicTo(double target, double seconds)
        {
            target = Clamp01(target);
            if (target > 0)
                MusicSetting = target;
            if (seconds <= 0)
            {
                Music = target;
                fading = false;
                return;
            }
            fadeFrom = Music;
            fadeTo = target;
            fadeDuration = seconds;
            fadeElapsed = 0;
            fading = true;
        }

        /// <summary>`duck music by &lt;n&gt; for &lt;s&gt;`: drop the music by n (0.6 = 60%) for s
        /// seconds — ramp down, hold, ramp back. A second duck replaces the first.</summary>
        public void DuckMusic(double amount, double seconds)
        {
            amount = Clamp01(amount);
            if (amount <= 0 || seconds <= 0)
                return;
            duckAmount = amount;
            duckDuration = seconds;
            duckElapsed = 0;
        }

        /// <summary>`play music` / `loop music`: the new track owns the music player. The fade and
        /// duck of the previous track are dropped, and a level left below the setting ramps back up
        /// over <see cref="CrossfadeSeconds"/>.</summary>
        public void StartMusic(string name, bool loop)
        {
            Track = string.IsNullOrEmpty(name) ? "" : name.Trim();
            TrackLooping = loop;
            Playing = true;
            Playhead = 0;
            duckAmount = 0;
            duckElapsed = 0;
            if (Music < MusicSetting)
                FadeMusicTo(MusicSetting, CrossfadeSeconds);
        }

        /// <summary>`stop music`: playback stops; the music level stays where it is.</summary>
        public void StopMusic()
        {
            Playing = false;
            Track = "";
            Playhead = 0;
            fading = false;
        }

        /// <summary>The duck's multiplier right now: 1 outside a duck, dipping to 1 - amount in the
        /// middle, with a short attack and release inside the authored time.</summary>
        public double DuckMultiplier
        {
            get
            {
                if (duckAmount <= 0 || duckDuration <= 0)
                    return 1;
                double t = duckElapsed;
                if (t >= duckDuration)
                    return 1;
                double attack = Math.Min(DuckAttackSeconds, duckDuration / 3.0);
                double release = Math.Min(DuckReleaseSeconds, duckDuration / 3.0);
                if (attack > 0 && t < attack)
                    return 1 - duckAmount * (t / attack);
                if (release > 0 && t > duckDuration - release)
                    return 1 - duckAmount * ((duckDuration - t) / release);
                return 1 - duckAmount;
            }
        }

        /// <summary>What the music source's volume should be this tick (0–1).</summary>
        public double EffectiveMusicVolume => Clamp01(Master * Music * DuckMultiplier);
        /// <summary>What every one-shot source's volume should be this tick (0–1).</summary>
        public double EffectiveSoundVolume => Clamp01(Master * Sound);

        /// <summary>Advances the fade, the duck and the playhead. Called once per tick.</summary>
        public void Update(double seconds)
        {
            if (seconds < 0 || double.IsNaN(seconds))
                seconds = 0;

            if (Playing)
                Playhead += seconds;

            if (fading)
            {
                fadeElapsed += seconds;
                if (fadeElapsed >= fadeDuration)
                {
                    Music = fadeTo;
                    fading = false;
                }
                else
                {
                    Music = fadeFrom + (fadeTo - fadeFrom) * (fadeElapsed / fadeDuration);
                }
            }

            if (duckAmount > 0)
            {
                duckElapsed += seconds;
                if (duckElapsed >= duckDuration)
                {
                    duckAmount = 0;
                    duckElapsed = 0;
                }
            }
        }
    }
}
