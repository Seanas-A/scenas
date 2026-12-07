// Outil de diagnostic en ligne de commande. Lecture seule : il n'applique jamais rien aux écrans.
//
//   (sans argument)     liste les écrans connus de Windows et leur identité.
//   capture [fichier]   enregistre dans un fichier JSON ce que Windows renvoie sur cette machine
//                       (écrans, modes, sorties audio, durées des appels). Ce fichier sert de jeu
//                       d'essai aux tests : il permet de faire tourner le moteur sur une
//                       configuration qu'on n'a pas sous la main. Aucun nom de machine, aucun
//                       chemin système ; marques, modèles et noms des écrans et des sorties
//                       audio sont remplacés par des pseudonymes. --noms-reels les garde.
//   perf                chronomètre les appels Windows utilisés par l'application.
//   probe               demande à Windows, en validation seule (rien n'est appliqué), s'il
//                       accepterait des dispositions fabriquées : trou, recouvrement, contact par
//                       le coin, bord commun court. Sert à vérifier nos règles de disposition.
//   scenes              pour chaque scène enregistrée : ce que le moteur demanderait à Windows, si
//                       c'est déjà en place, et si Windows l'accepterait (validation seule).
//   audio               les sorties audio actives, celle que chaque scène choisirait, puis
//                       redemande à Windows la sortie par défaut actuelle : rien ne change, mais
//                       cela vérifie que Windows accepte notre appel de changement.

using DisplayScenes.Core;
using DisplayScenes.Core.Audio;
using DisplayScenes.Core.Display;
using DisplayScenes.Core.Storage;
using DisplayScenes.Core.Platform;
using DisplayScenes.EngineTest;
using WindowsDisplayAPI.DisplayConfig;

switch (args.FirstOrDefault())
{
    case null:
        ListDisplays();
        return 0;

    case "capture":
        var keepRealNames = args.Contains("--noms-reels");
        var path = args.Skip(1).FirstOrDefault(a => !a.StartsWith("--")) ?? "capture.json";
        var capture = Diagnostics.Capture(keepRealNames);
        File.WriteAllText(path, DiagnosticCaptureFile.ToJson(capture));
        Console.WriteLine($"Capture écrite : {Path.GetFullPath(path)}");
        Console.WriteLine($"  {capture.Topology.Targets.Count} sorties connues, {capture.Topology.ActivePaths.Count} écrans allumés, " +
                          $"{capture.Audio.PlaybackDevices.Count} sorties audio.");
        return 0;

    case "perf":
        foreach (var pass in new[] { 1, 2 })
        {
            Console.WriteLine($"--- passe {pass} ---");
            foreach (var timing in Diagnostics.Capture(keepRealNames: false).Timings)
                Console.WriteLine($"{timing.Milliseconds,9:0.0} ms  {timing.Call}");
        }
        return 0;

    case "probe":
        foreach (var verdict in LayoutProbe.Run())
            Console.WriteLine($"{(verdict.AcceptedAsIs ? "acceptée" : "refusée "),-9} | avec ajustements permis : {(verdict.AcceptedWithChanges ? "acceptée" : "refusée "),-9} | {verdict.Layout}");
        return 0;

    case "scenes":
        var snapshot = SceneEngine.Snapshot();
        foreach (var scene in SceneStore.Load())
        {
            Console.WriteLine($"--- {scene.Name} ---");
            try
            {
                var plan = ScenePlanner.Plan(scene, snapshot.Statuses);
                foreach (var screen in plan.Screens)
                    Console.WriteLine($"  {screen.Mode.Size} à {screen.Mode.RefreshRateHz} Hz en ({screen.X}, {screen.Y})" +
                                      (screen.IsPrimary ? ", principal" : ""));
                foreach (var notice in plan.Notices) Console.WriteLine($"  annonce : {notice}");
                Console.WriteLine($"  déjà en place : {(plan.IsInPlace(snapshot.Statuses) ? "oui" : "non")} | " +
                                  $"filet de sécurité : {(plan.IsRisky(snapshot.Statuses) ? "armé" : "non armé")} | " +
                                  $"Windows : {(SceneEngine.Validate(scene, snapshot) ? "accepte" : "REFUSE")}");
            }
            catch (DisplaySceneException ex)
            {
                Console.WriteLine($"  refusée par le moteur : {ex.Message}");
            }
        }
        return 0;

    case "audio":
        var outputs = new WindowsAudioOutputs();
        var active = outputs.ListActive();
        var defaultId = outputs.DefaultId();
        foreach (var output in active)
            Console.WriteLine($"{(output.Id == defaultId ? "par défaut" : ""),-11} {output.Name}" +
                              (output.ScreenModelKey is { } key ? $"  (écran {key})" : ""));
        foreach (var scene in SceneStore.Load().Where(s => !string.IsNullOrWhiteSpace(s.AudioNamePattern)))
            Console.WriteLine($"scène « {scene.Name} » : " +
                              (active.FirstOrDefault(o => AudioEngine.Matches(o.Name, scene.AudioNamePattern!))?.Name ?? "AUCUNE SORTIE NE CORRESPOND"));
        if (defaultId is null)
        {
            Console.WriteLine("Aucune sortie par défaut : appel de changement non vérifié.");
            return 0;
        }
        outputs.SetDefault(defaultId);
        Console.WriteLine(outputs.DefaultId() == defaultId
            ? "Appel de changement accepté par Windows (sortie par défaut inchangée)."
            : "ANOMALIE : la sortie par défaut a changé.");
        return 0;

    default:
        Console.Error.WriteLine($"Commande inconnue : {args[0]}. Commandes : capture [fichier] [--noms-reels], perf, probe, scenes, audio.");
        return 1;
}

static void ListDisplays()
{
    foreach (var display in DisplayEngine.ListKnownDisplays())
    {
        var mode = display.Resolution is { } resolution && display.RefreshRateHz is { } hz
            ? $"{resolution.Width} × {resolution.Height} @ {hz:0.#} Hz"
            : "—";
        Console.WriteLine(
            $"{display.Name,-24} actif={display.IsActive,-6} primaire={display.IsPrimary,-6} " +
            $"disponible={display.IsAvailable,-6} {mode}");
    }

    Console.WriteLine();
    Console.WriteLine("--- Mise à l'échelle des écrans allumés ---");
    foreach (var path in WindowsTopologyReader.Capture().ActivePaths)
    {
        var scale = path.Scale is { } s
            ? $"{s.CurrentPercent} % (recommandé {s.RecommendedPercent} %, maximum {s.MaximumPercent} %)"
            : "inconnue";
        Console.WriteLine($"{path.Width} × {path.Height} en ({path.PositionX}, {path.PositionY}) : {scale}");
    }

    Console.WriteLine();
    Console.WriteLine("--- Identité (DevicePath/EDID/connecteur) ---");
    foreach (var target in PathDisplayTarget.GetDisplayTargets().DistinctBy(t => (t.Adapter, t.TargetId)))
    {
        Console.WriteLine(
            $"{NameOf(target),-24} TargetId={target.TargetId,-4} Connecteur={target.ConnectorInstance,-3} " +
            $"EDID={target.EDIDManufactureCode}:{target.EDIDProductCode,-6} DevicePath={target.DevicePath}");
    }
}

// Le nom n'est pas lisible pour certaines sorties (virtuelles, sans EDID) : la lecture lève.
static string NameOf(PathDisplayTarget target)
{
    try { return target.FriendlyName; }
    catch (Exception) { return $"(sans nom, cible #{target.TargetId})"; }
}
