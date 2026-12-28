using System;
using System.Collections.Generic;
using System.Linq;

namespace Anima.C2E.Life{
    /// <summary>The original engine's behaviour-changing bugs. Each one can be
    /// switched to a fixed version; the default is the engine's own (buggy) behaviour, so the
    /// bit-for-bit checks keep passing with no switch set.</summary>
    public enum Quirk
    {
        // They change behaviour.
        MateMutationUnscaled,     // DonateSperm/AcceptSperm: chance/degree loci through __ftol unscaled -> 0
        CrossStartParentRates,    // Genome::Cross: the starting parent's mutation rates for every gene
        KinOwnParents,            // SetSeenFriendOrFoe: compares own monikers, so everyone is kin
        Category40,               // PayAttentionToAgent: lets category 40 through (one past the end)
        UnknownWordLetterStep,    // ParseSentence: after an unknown word, move on one letter
        PhraseSearchOffset,       // ParseSentence: phrase search starts at start + end + 1
        DefinitelyFallthrough,    // "definitely" adds "2o" (missing break)
        DoubleSpaceSqueeze,       // the double-space squeeze never runs (npos compared with 0)
        // Bit 8 was CategoryNameSpace, a misread (HearSentence compares
        // substr(0, size-1), without the added space, so DS does teach it). Reserved so the
        // saved bits of the later switches keep their meaning; not in All.
        ReservedBit8,
        VerbStrengthByNeuron,     // heard verb strength uses Verbs[neuron], not Verbs[script]
        InstinctVerbRawNeuron,    // Instinct::Process: verb input uses the raw neuron number
        GoodActionNoTarget,       // the good-action opinion check runs with no target
        GrendelSkipBadAction,     // grendels skip the bad-action check
        // Hidden by the shipped data.
        ReceptorAveraging,        // receptors on one locus average instead of adding
        DeathTestSums,            // death-locus test on sums, locus from the last receptor visited
        EmptyReceptorGroup,       // an empty receptor group writes through a stale pointer
        // (GetLimbData's stale part data and GetHeadData's head end y have no switch: the
        // terrarium draws parts a..n only, no ears or hair, and never uses head end y.)
        FriendOrFoeReload,        // ResolveFriendAndFoe: one shared flag, later dead slots not looked up
        WinnerTakesAllCodon,      // the lobe gene's winner-takes-all codon is ignored
        OrganGenerationGap,       // organ genes after a generation gap are never used
        // Found by comparing with the Community Edition engine, which fixed them.
        LikeReplyLoop,            // HearSentence: a creature's opinion statement counts as asking one, so replies loop
        OrganFullLifeForce,       // Organ::Init: life force clamped the wrong way, every organ starts at 1.0
        RandomConnectDuplicates,  // Tract random wiring: the duplicate check passes one neuron as both ends
        DreamWipesOpinions,       // Brain::ClearActivity while dreaming zeroes forf state 0, the friend-or-foe opinions
    }
}
