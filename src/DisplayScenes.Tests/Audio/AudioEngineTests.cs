using DisplayScenes.Core.Audio;
using DisplayScenes.Core.DisplayRegistry;
using DisplayScenes.Core.Models;
using DisplayScenes.Core.Platform;

namespace DisplayScenes.Tests.Audio;

public class AudioEngineTests
{
    private static readonly AudioOutput Speakers = new("id-enceintes", "Enceintes (Carte son)");
    private static readonly AudioOutput Headset = new("id-casque", "Casque (Sans fil)");
    private static readonly AudioOutput Television = new("id-tele", "Télé (Sortie HDMI)");

    /// <summary>Des sorties factices. <see cref="Arrivals"/> : sorties qui n'apparaissent qu'à
    /// partir de la n-ième lecture de la liste.</summary>
    private sealed class FakeOutputs : IAudioOutputs
    {
        private readonly List<AudioOutput> _present;
        private int _reads;

        public FakeOutputs(string? defaultId, params AudioOutput[] present) =>
            (Default, _present) = (defaultId, present.ToList());

        public string? Default { get; private set; }
        public Dictionary<int, AudioOutput> Arrivals { get; } = new();
        public List<string> Sets { get; } = new();

        public IReadOnlyList<AudioOutput> ListActive()
        {
            if (Arrivals.Remove(++_reads, out var arrived)) _present.Add(arrived);
            return _present.ToList();
        }

        public string? DefaultId() => Default;

        public void SetDefault(string id)
        {
            Sets.Add(id);
            Default = id;
        }
    }

    private static readonly Action<TimeSpan> NoPause = _ => { };

    [Fact]
    public void Met_par_défaut_la_sortie_qui_correspond_et_rend_celle_d_avant()
    {
        var outputs = new FakeOutputs(Speakers.Id, Speakers, Headset);

        var done = new AudioEngine(outputs, NoPause).SwitchDefaultPlayback("casque*", TimeSpan.Zero);

        Assert.Equal(new AudioSwitch(Found: true, Speakers.Id), done);
        Assert.Equal(Headset.Id, outputs.Default);
    }

    [Fact]
    public void Ne_touche_à_rien_quand_la_sortie_est_déjà_par_défaut()
    {
        var outputs = new FakeOutputs(Headset.Id, Speakers, Headset);

        var done = new AudioEngine(outputs, NoPause).SwitchDefaultPlayback("Casque*", TimeSpan.Zero);

        Assert.Equal(new AudioSwitch(Found: true, PreviousId: null), done);
        Assert.Empty(outputs.Sets);
    }

    [Fact]
    public void Dit_qu_elle_est_introuvable_sans_attendre_quand_aucune_patience_n_est_accordée()
    {
        var outputs = new FakeOutputs(Speakers.Id, Speakers);
        var pauses = 0;

        var done = new AudioEngine(outputs, _ => pauses++).SwitchDefaultPlayback("Télé*", TimeSpan.Zero);

        Assert.Equal(new AudioSwitch(Found: false, PreviousId: null), done);
        Assert.Equal(0, pauses);
        Assert.Empty(outputs.Sets);
    }

    [Fact]
    public void Attend_la_sortie_d_un_écran_qui_vient_de_s_allumer()
    {
        var outputs = new FakeOutputs(Speakers.Id, Speakers) { Arrivals = { [4] = Television } };
        var waited = TimeSpan.Zero;

        var done = new AudioEngine(outputs, pause => waited += pause)
            .SwitchDefaultPlayback("Télé*", TimeSpan.FromSeconds(5));

        Assert.Equal(new AudioSwitch(Found: true, Speakers.Id), done);
        Assert.Equal(Television.Id, outputs.Default);
        Assert.InRange(waited, TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Renonce_une_fois_la_patience_écoulée()
    {
        var outputs = new FakeOutputs(Speakers.Id, Speakers);
        var waited = TimeSpan.Zero;
        var patience = TimeSpan.FromSeconds(2);

        var done = new AudioEngine(outputs, pause => waited += pause).SwitchDefaultPlayback("Télé*", patience);

        Assert.False(done.Found);
        Assert.Equal(patience, waited);
        Assert.Empty(outputs.Sets);
    }

    [Fact]
    public void Ne_remet_une_sortie_par_défaut_que_si_elle_est_encore_là()
    {
        var outputs = new FakeOutputs(Speakers.Id, Speakers, Headset);
        var engine = new AudioEngine(outputs, NoPause);

        engine.SetDefaultPlayback(Television.Id);
        Assert.Empty(outputs.Sets);

        engine.SetDefaultPlayback(Headset.Id);
        Assert.Equal(Headset.Id, outputs.Default);
    }

    [Fact]
    public void Lit_les_sorties_qui_portent_un_nom_et_celle_par_défaut()
    {
        var state = new AudioEngine(new FakeOutputs(Headset.Id, Speakers, Headset, new AudioOutput("id-muet", "")), NoPause).Read();

        Assert.Equal(new[] { Speakers, Headset }, state.Outputs);
        Assert.Equal(Headset, state.Default);
        Assert.Null(new AudioEngine(new FakeOutputs(null, Speakers), NoPause).Read().Default);
    }

    // ------------------------------------------------------------------ une scène est-elle en place ?

    [Theory]
    [InlineData("", true)]                 // la scène ne demande rien
    [InlineData("Casque*", true)]          // sa sortie est déjà par défaut
    [InlineData("Enceintes*", false)]      // sa sortie existe et n'est pas par défaut
    [InlineData("Télé*", true)]            // sa sortie n'existe pas : l'appliquer ne changerait rien
    public void Le_son_est_en_place_quand_le_demander_ne_changerait_rien(string pattern, bool expected) =>
        Assert.Equal(expected, new AudioState(new[] { Speakers, Headset }, Headset.Id).IsInPlace(pattern));

    // ------------------------------------------------------------------ sorties proposées à une scène

    private static readonly AudioOutput OfTelevision = Television with { ScreenModelKey = "TEL:1" };
    private static readonly AudioOutput OfMonitor = new("id-moniteur", "Moniteur (Sortie DisplayPort)", "MON:2");

    private static DisplayStatus Lit(string id) =>
        new(new DisplayRegistryEntry { Id = id }, IsConnectedNow: true, IsActiveNow: true, false, 1920, 1080, 60, 0, 0);

    private static DisplayPlacement Placement(string id, bool on) => new() { DisplayRegistryEntryId = id, On = on };

    [Fact]
    public void Une_scène_ne_se_voit_pas_proposer_le_son_d_un_écran_qu_elle_éteint()
    {
        var audio = new AudioState(new[] { Headset, OfTelevision, OfMonitor }, Headset.Id);
        var statuses = new[] { Lit("TEL:1"), Lit("MON:2") };

        var offered = audio.OfferedTo(new[] { Placement("TEL:1", on: false), Placement("MON:2", on: true) }, statuses);

        Assert.Equal(new[] { Headset, OfMonitor }, offered);
    }

    [Fact]
    public void Un_écran_absent_de_la_scène_compte_comme_éteint()
    {
        var audio = new AudioState(new[] { Headset, OfTelevision }, Headset.Id);

        Assert.Equal(new[] { Headset }, audio.OfferedTo(new[] { Placement("MON:2", on: true) }, new[] { Lit("TEL:1"), Lit("MON:2") }));
    }

    [Fact]
    public void Entre_deux_écrans_identiques_le_son_reste_proposé_tant_que_l_un_reste_allumé()
    {
        var audio = new AudioState(new[] { OfMonitor }, null);
        var statuses = new[] { Lit("MON:2"), Lit("MON:2#2") };

        Assert.Single(audio.OfferedTo(new[] { Placement("MON:2", on: false), Placement("MON:2#2", on: true) }, statuses));
        Assert.Empty(audio.OfferedTo(new[] { Placement("MON:2", on: false), Placement("MON:2#2", on: false) }, statuses));
    }

    [Fact]
    public void Une_sortie_dont_l_écran_n_est_pas_reconnu_reste_proposée()
    {
        var audio = new AudioState(new[] { OfTelevision }, null);

        Assert.Single(audio.OfferedTo(new[] { Placement("MON:2", on: true) }, new[] { Lit("MON:2") }));
    }

    [Fact]
    public void Lit_le_code_du_fabricant_d_un_écran()
    {
        // « ABC » : A = 1, B = 2, C = 3 sur cinq bits chacun, soit 0x0443, octets inversés.
        Assert.Equal("ABC", WindowsAudioOutputs.ManufacturerCode(0x4304));
    }

    [Theory]
    [InlineData("Casque (Sans fil)", "Casque (Sans fil)", true)]
    [InlineData("Casque (Sans fil)", "casque*", true)]
    [InlineData("Casque (Sans fil)", "*sans fil*", true)]
    [InlineData("Casque (Sans fil)", "Casqu? (Sans fil)", true)]
    [InlineData("Casque (Sans fil)", "Casque", false)]
    [InlineData("Casque (Sans fil)", "Casque .Sans fil.", false)]
    [InlineData("", "*", false)]
    public void Compare_un_nom_à_un_motif(string name, string pattern, bool expected) =>
        Assert.Equal(expected, AudioEngine.Matches(name, pattern));
}
