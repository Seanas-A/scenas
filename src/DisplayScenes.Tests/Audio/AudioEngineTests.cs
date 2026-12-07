using DisplayScenes.Core.Audio;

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
    public void Donne_le_nom_de_la_sortie_par_défaut_et_la_liste_des_noms()
    {
        var engine = new AudioEngine(new FakeOutputs(Headset.Id, Speakers, Headset, new AudioOutput("id-muet", "")), NoPause);

        Assert.Equal(Headset.Name, engine.GetCurrentDefaultPlaybackName());
        Assert.Equal(new[] { Speakers.Name, Headset.Name }, engine.ListPlaybackDeviceNames());
        Assert.Null(new AudioEngine(new FakeOutputs(null, Speakers), NoPause).GetCurrentDefaultPlaybackName());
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
