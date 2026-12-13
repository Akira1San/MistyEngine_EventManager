using System;
using System.Collections.Generic;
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
    }

    private static readonly List<HeardSound> heardSounds = new List<HeardSound>();
    private static readonly Dictionary<SheetInstance, int> lastHeardBySheet = new Dictionary<SheetInstance, int>();
    private static int nextSoundId = 1;
    private const float HeardWindow = 1.0f;

    public static void RecordSound(string name, Vector3 position)
    {
        if (string.IsNullOrEmpty(name))
            return;
        heardSounds.Add(new HeardSound { Id = nextSoundId++, Name = name, Position = position, Time = Misty.Time.time });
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
        if (sheet == null || string.IsNullOrEmpty(name))
            return false;
        int last = lastHeardBySheet.TryGetValue(sheet, out int seen) ? seen : 0;
        float cutoff = Misty.Time.time - HeardWindow;
        int best = last;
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
            if (h.Id > best)
            {
                best = h.Id;
                found = true;
            }
        }
        if (found)
            lastHeardBySheet[sheet] = best;
        return found;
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
    /// One dialogue voice-over (Task 50 Part C, wired for 62g). Misty cannot load a clip at run
    /// time, so the clip name resolves to a bank actor of that name — the same rule `play sound`
    /// and `play music` follow. One channel: the playing clip stops first. The bank plays flat (it
    /// is a plain `AudioSource`, not a spatial one), and the voice is put on the sound bus so
    /// `when me hears` can answer it.
    /// </summary>
    private void PlayVoiceClip(EventContext context, string clip)
    {
        StopVoiceClip();
        if (string.IsNullOrEmpty(clip))
            return;
        GameObject bank = GameObject.Find(clip);
        AudioSource source = bank != null ? bank.GetComponent<AudioSource>() : null;
        if (source == null)
        {
            WarnOnce("voice:" + clip,
                "`@voice " + clip + "` has no bank actor of that name with an AudioSource — add one with the clip, the way `play sound` finds its banks");
            return;
        }
        source.volume = (float)Audio.EffectiveSoundVolume;
        source.Play();
        voiceSource = source;
        RecordSound(clip, bank.transform.position);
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
    /// Plays a shot: the weapon's sound goes on the sound bus (so `when me hears "gunshot"`
    /// answers) and is played by a sound-bank object of that name when the scene has one, exactly
    /// like `play sound` does.
    /// </summary>
    private void EmitShotSound(string name, Vector3 position)
    {
        if (string.IsNullOrEmpty(name))
            return;
        RecordSound(name, position);
        GameObject bank = GameObject.Find(name);
        AudioSource source = bank != null ? bank.GetComponent<AudioSource>() : null;
        if (source == null)
            return;
        source.volume = (float)Audio.EffectiveSoundVolume;
        source.Play();
    }
}
