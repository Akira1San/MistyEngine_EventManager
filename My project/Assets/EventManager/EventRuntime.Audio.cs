using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Sound memory and the music mix (section 63 step 2): the `HeardSound` ring, `RecordSound`/`Heard`/`HeardNew` so `when me hears` has an answer, `UpdateAudio` for the music fade and duck, and `EmitShotSound` for a weapon shot. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    private struct HeardSound
    {
        public int Id;
        public string Name;
        public Vector3 Position;
        public float Time;
        /// <summary>The actor that made the sound (GTA2 gameplay trigger upgrade), read as
        /// `other` by `when me hears "<name>" from <thing>`.</summary>
        public object Source;
        public string SourceName;
    }

    private static readonly List<HeardSound> heardSounds = new List<HeardSound>();
    /// <summary>Last random step-clip index per actor and material, so a step never repeats the
    /// previous clip when the list has more than one entry (62 audio clips).</summary>
    private readonly Dictionary<string, int> lastStepIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<SheetInstance, int> lastHeardBySheet = new Dictionary<SheetInstance, int>();
    private static int nextSoundId = 1;
    private const float HeardWindow = 1.0f;

    /// <summary>
    /// Loads a sound file by loose name or path (Misty 0.5.4 <c>Resources.LoadAudioClip</c>):
    /// <c>hurt</c>, <c>sounds/hurt.wav</c> and <c>Assets/sounds/WAVS/HIT.WAV</c> all find their
    /// clip, and a full path wins over a basename match. Null when no clip file answers.
    /// </summary>
    internal static AudioClip LoadClip(string written)
    {
        foreach (string candidate in AudioClips.CandidatePaths(written))
        {
            AudioClip clip = Resources.LoadAudioClip(candidate);
            if (clip != null)
                return clip;
        }
        return null;
    }

    public static void RecordSound(string name, Vector3 position, object source = null, string sourceName = null)
    {
        if (string.IsNullOrEmpty(name))
            return;
        heardSounds.Add(new HeardSound
        {
            Id = nextSoundId++,
            Name = name,
            Position = position,
            Time = Misty.Time.time,
            Source = source,
            SourceName = sourceName ?? "",
        });
        float cutoff = Misty.Time.time - 2.0f;
        for (int i = heardSounds.Count - 1; i >= 0; i--)
            if (heardSounds[i].Time < cutoff)
                heardSounds.RemoveAt(i);
    }

    public static bool Heard(string name, Vector3 listener, float dist)
    {
        if (string.IsNullOrEmpty(name))
            return false;
        float cutoff = Misty.Time.time - HeardWindow;
        for (int i = 0; i < heardSounds.Count; i++)
        {
            HeardSound h = heardSounds[i];
            if (h.Time < cutoff)
                continue;
            if (!string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;
            if ((h.Position - listener).magnitude <= dist)
                return true;
        }
        return false;
    }

    public static bool HeardNew(SheetInstance sheet, string name, Vector3 listener, float dist)
    {
        return HeardNew(sheet, name, listener, dist, "", out _);
    }

    /// <summary>
    /// The `when me hears "<name>" from <thing>` form (GTA2 gameplay trigger upgrade): like
    /// <see cref="HeardNew(SheetInstance,string,Vector3,float)"/>, but a non-empty
    /// <paramref name="sourceName"/> only accepts a sound made by that actor, and
    /// <paramref name="source"/> hands the actor that made the matching sound back as `other`.
    /// </summary>
    public static bool HeardNew(SheetInstance sheet, string name, Vector3 listener, float dist,
        string sourceName, out object source)
    {
        source = null;
        if (sheet == null || string.IsNullOrEmpty(name))
            return false;
        int last = lastHeardBySheet.TryGetValue(sheet, out int seen) ? seen : 0;
        float cutoff = Misty.Time.time - HeardWindow;
        int best = last;
        object bestSource = null;
        bool found = false;
        for (int i = 0; i < heardSounds.Count; i++)
        {
            HeardSound h = heardSounds[i];
            if (h.Id <= last || h.Time < cutoff)
                continue;
            if (!string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;
            if ((h.Position - listener).magnitude > dist)
                continue;
            if (!string.IsNullOrEmpty(sourceName) && !SoundSourceMatches(h.SourceName, sourceName))
                continue;
            if (h.Id > best)
            {
                best = h.Id;
                bestSource = h.Source;
                found = true;
            }
        }
        if (found)
        {
            lastHeardBySheet[sheet] = best;
            source = bestSource;
        }
        return found;
    }

    /// <summary>True when a recorded sound source name is the actor the trigger names, ignoring
    /// case and a numbered clone suffix (`Guard 2`) or `(Clone)` tail.</summary>
    private static bool SoundSourceMatches(string recorded, string wanted)
    {
        if (string.IsNullOrEmpty(recorded) || string.IsNullOrEmpty(wanted))
            return false;
        string a = recorded.Trim();
        string b = wanted.Trim();
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            return true;
        const string cloneSuffix = "(Clone)";
        if (a.EndsWith(cloneSuffix, StringComparison.OrdinalIgnoreCase))
            a = a.Substring(0, a.Length - cloneSuffix.Length).Trim();
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            return true;
        return a.StartsWith(b + " ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The audio tick (Task 31): <see cref="AudioMix"/> advances its fade, duck and playhead, and
    /// the one music source takes the mix's volume. The duck now has an attack and a release ramp
    /// (62g, the source's rule) instead of a hard dip, and a fade out then in comes back to the
    /// authored level.
    /// </summary>
    private void UpdateAudio()
    {
        Audio.Update(Misty.Time.deltaTime);
        if (currentMusic != null)
        {
            double playhead = Audio.Playhead;
            currentMusic.volume = (float)Audio.EffectiveMusicVolume;
            Audio.Playhead = playhead;
        }
    }

    /// <summary>
    /// One dialogue voice-over (Task 50 Part C, wired for 62g and runtime clips). The name resolves
    /// to a bank actor of that name for the flat source, and the clip file is loaded into it when
    /// one answers (<c>AudioSource.clip</c>, Misty 0.5.4) — else its authored clip plays. One
    /// channel: the playing clip stops first. The voice is put on the sound bus so `when me hears`
    /// can answer it.
    /// </summary>
    private void PlayVoiceClip(EventContext context, string clip)
    {
        StopVoiceClip();
        if (string.IsNullOrEmpty(clip))
            return;
        GameObject bank = FindNamedActor(clip);
        AudioSource source = bank != null ? bank.GetComponent<AudioSource>() : null;
        if (source == null)
        {
            WarnOnce("voice:" + clip,
                "`@voice " + clip + "` has no bank actor of that name with an AudioSource — add one (its clip is loaded at run time when a sound file of that name exists)");
            return;
        }
        AudioClip loaded = LoadClip(clip);
        if (loaded != null)
            source.clip = loaded;
        source.volume = (float)Audio.EffectiveSoundVolume;
        source.Play();
        voiceSource = source;
        RecordSound(clip, bank.transform.position, bank, bank.name);
    }

    /// <summary>Cuts the dialogue voice-over: a skip, `clear dialogue` or the close. Nothing
    /// playing is not an error.</summary>
    private void StopVoiceClip()
    {
        if (voiceSource == null)
            return;
        voiceSource.Stop();
        voiceSource = null;
    }

    /// <summary>
    /// Plays a shot or a fallback step sound: the noise goes on the sound bus (so `when me hears`
    /// answers), and a clip file of that name plays as a 3D one-shot with `PlayClipAtPoint` (no
    /// prepared Audio Source). A name with no clip file falls back to a sound-bank object of that
    /// name, the old rule.
    /// </summary>
    private void EmitShotSound(string name, Vector3 position, object sourceActor = null, string fromName = null)
    {
        if (string.IsNullOrEmpty(name))
            return;
        RecordSound(name, position, sourceActor, fromName);
        AudioClip clip = LoadClip(name);
        if (clip != null && AudioSource.PlayClipAtPoint(clip.path, position, (float)Audio.EffectiveSoundVolume, 1f))
            return;
        GameObject bank = FindNamedActor(name);
        AudioSource source = bank != null ? bank.GetComponent<AudioSource>() : null;
        if (source == null)
            return;
        source.volume = (float)Audio.EffectiveSoundVolume;
        source.Play();
    }
}
