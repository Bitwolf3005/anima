using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.Creatures;

/// <summary>A creature's speech as the world carries it out: Say (voice, script 126) and Shout (the stimulus to the
/// hearers). The <see cref="ICreatureHost"/> calls stay on the world and forward here.</summary>
public sealed class CreatureSpeech(C2EWorld w)
{
    /// <summary>LinguisticFaculty::Say @0043A6F0: unless GAME "engine_dumb_creatures" is 1, the voice for this life
    /// stage says the sentence; then, always, script 126 queued for every agent: P1 the sentence as said, P2 and FROM
    /// the speaker. It runs at the start of the next agent update (<see cref="C2EWorld.RunTick"/>).</summary>
    public void Say(Creature c, string text)
    {
        w.LastSaid[c.State.Self] = (text, w.Tick);
        w.Note($"{C2EWorld.NameOf(c)}: {text}");
        if (w.Scripting != null && w.Get(c.State.Self) is Agent me)
        {
            if (!(w.Settings!.TryGet("engine_dumb_creatures", out var dumb) && dumb.Kind == ValueKind.Int && dumb.Int == 1))
            {
                var g = c.Linguistic;
                if (!g.VoiceLoaded || g.VoiceStage < (int)c.Life.Stage)
                    if (w.Voices.Set(me, c.State.Genus, c.Life.Sex, (int)c.Life.Stage))
                        (g.VoiceLoaded, g.VoiceStage) = (true, (int)c.Life.Stage);
                w.Voices.Speak(me, text);
            }
            w.Scripting.Of(me);   // (its scripting side made first, as before)
            w.Scripting.ExecuteOnAllDeferred(126, me, EngineValue.Of(text), EngineValue.Of(me));
        }
    }

    /// <summary>LinguisticFaculty::Shout @0043AAB0: the remark as a stimulus to those who hear
    /// the speaker (receivers 0), from the speaker, with the sentence, verb <paramref name="a"/>
    /// and noun <paramref name="b"/>. The engine's hearers are in the same metaroom and within
    /// their hearing range (Agent::CanHear, see <see cref="AgentSenses.CanHear"/>). Dead creatures are skipped here;
    /// in the engine they get the stimulus and ignore it.</summary>
    public void Shout(Creature c, string text, int a, int b)
    {
        var me = w.Get(c.State.Self);
        if (me == null) return;
        foreach (var o in w.CollectionCreatures)
        {
            if (o == c || o.Life.State == LifeState.Dead || w.Get(o.State.Self) is not Agent oa || !w.Senses.CanHear(oa, me))
                continue;
            o.Stimulate(new Stimulus { Type = 0, From = c.State.Self, Sentence = text, Verb = a, Noun = b });
        }
    }
}
