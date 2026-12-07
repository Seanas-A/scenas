# Scènes d'écrans

Bascule entre des configurations d'écrans préconfigurées (scènes) en un clic, un raccourci
clavier ou depuis l'icône de la zone de notification. Gère la topologie des écrans (allumé/éteint,
principal, position, résolution, fréquence), l'audio par défaut, et persiste la configuration au
redémarrage de Windows.

> **État du projet** : refonte en cours. Il n'existe pas encore de version installable ; le code
> se compile à la main (voir « Build et publication »). Licence : [MIT](LICENSE).

Générique : aucun écran n'est codé en dur. L'app découvre les écrans réels et les garde dans un
registre persistant ; les scènes référencent ce registre, pas des noms de matériel.

## Structure

```
src/
  DisplayScenes.Core/          Moteur : registre d'écrans (DisplayRegistry), plan d'une scène
                                (ScenePlanner) et son envoi à Windows (WindowsTopologyWriter), audio,
                                stockage JSON, migration v1→v2, raccourcis, démarrage auto.
  DisplayScenes.Tray/          Process résident (WinForms) : icône, menu, raccourcis globaux,
                                filet de sécurité pour les scènes risquées. ~38 Mo de RAM.
  DisplayScenes.App/           Fenêtre de gestion (WPF) : cartes de scènes (aperçu à l'échelle
                                réelle), éditeur avec canevas de positionnement par glisser-
                                déposer, réglages. Lancée à la demande depuis le tray.
  DisplayScenes.EngineTest/    Diagnostic en ligne de commande, lecture seule : liste les écrans
                                réels, enregistre une capture, chronomètre les appels Windows.
  DisplayScenes.Tests/         Tests automatisés (`dotnet test src/DisplayScenes.sln`), lancés
                                aussi à chaque push par GitHub Actions.
```

Pas d'IPC entre Tray et App : chaque process relit l'état réel des écrans à chaque besoin.
`scenes.json`, `settings.json` et `displays.json` sont surveillés par le Tray (rechargement à chaud).

## La disposition des écrans (`DisplayScenes.Core/Layout`)

Toute la géométrie est en pixels réels, dans des fonctions pures sans interface ; le dessin de
l'éditeur n'en est qu'une vue.

- **Disposition valide** (`LayoutRules`) : aucun écran n'en recouvre un autre, et tous forment un
  seul bloc relié par des bords communs d'au moins `MinSharedEdge` pixels. Un contact par le coin
  ne compte pas. Windows refuse les trous et les recouvrements et réarrange alors « de manière non
  définie » ; on ne lui envoie donc que des dispositions valides.
- **Une seule primitive** (`ContactGeometry.NearestContactTranslation`) : le plus petit déplacement
  qui colle un groupe d'écrans à un autre sans rien recouvrir. Écarter un écran lâché sur un autre
  et rapprocher un écran lâché à l'écart (même en diagonale) sont le même calcul.
- **Une seule règle** (`LayoutSolver.Settle`) : les écrans qui tenaient ensemble bougent d'un seul
  tenant, et on réunit à chaque étape les deux groupes qui demandent le plus petit déplacement, en
  commençant par ceux qui se recouvrent. L'écran qu'on vient de lâcher ne bouge pas : ce sont les
  autres qui lui font de la place.
- Les distances se mesurent en proportion de l'écran lâché (largeurs et hauteurs d'écran), pour
  que le comportement ne dépende pas des résolutions.

Les garanties (résultat toujours valide, disposition valide inchangée, indépendance à l'ordre des
écrans) sont vérifiées sur des milliers de dispositions aléatoires ; les comportements attendus
(écran détaché en diagonale, écran du milieu déplacé, lâcher sur une jonction, échange) sont
décrits un par un dans `DisplayScenes.Tests/Layout/LayoutScenarioTests.cs`.

## Diagnostic et captures réelles

L'application a été développée sur une seule machine. Pour la tester sur des configurations qu'on
n'a pas sous la main, l'outil de diagnostic enregistre ce que Windows renvoie réellement :

```powershell
dotnet run --project src\DisplayScenes.EngineTest -c Release -- capture ma-machine.json
dotnet run --project src\DisplayScenes.EngineTest -c Release -- perf
dotnet run --project src\DisplayScenes.EngineTest -c Release -- probe
dotnet run --project src\DisplayScenes.EngineTest -c Release -- scenes
dotnet run --project src\DisplayScenes.EngineTest -c Release -- audio
```

- `capture` écrit un fichier JSON : sorties vidéo connues, écrans allumés (position, taille,
  fréquence, rotation), modes proposés, sorties audio, durée de chaque appel. Il ne contient ni nom
  de machine ni chemin système, et rien qui désigne le matériel : marques, modèles et noms des
  écrans et des sorties audio sont remplacés par des pseudonymes (deux écrans du même modèle
  gardent le même). `--noms-reels` les garde, pour un diagnostic chez soi. Déposé dans `src/DisplayScenes.Tests/Fixtures/`, il devient un jeu d'essai : les
  tests le rejouent sans le matériel. **Une capture d'une autre configuration est la contribution
  la plus utile au projet.**
- `perf` affiche la durée des appels Windows utilisés par l'application.
- `probe` demande à Windows, en validation seule (drapeau `SDC_VALIDATE`, rien n'est appliqué),
  s'il accepterait des dispositions fabriquées.
- `audio` liste les sorties audio actives et celle que chaque scène choisirait, puis redemande
  à Windows la sortie par défaut actuelle : rien ne change, mais cela vérifie que Windows accepte
  l'appel de changement.
- `scenes` affiche, pour chaque scène enregistrée, ce que le moteur demanderait à Windows, si
  c'est déjà en place, si le filet de sécurité s'armerait, et si Windows l'accepterait (validation
  seule, rien n'est appliqué).

Ce que `probe` a montré (Windows 11, build 26300) : la validation de Windows **accepte** un trou,
un recouvrement et un contact par le coin, et ne **refuse** que l'écran principal ailleurs qu'en
(0, 0). Elle ne protège donc pas des dispositions invalides : c'est au moment d'appliquer que
Windows les réarrange à sa façon. D'où la règle : le moteur ne doit s'appuyer que sur ses propres
règles de disposition, jamais sur la validation de Windows.

## Le registre d'écrans (`displays.json`)

Chaque écran déjà vu au moins une fois est enregistré, identifié par son **EDID** (constructeur +
modèle) — vérifié stable à travers un changement de port, contrairement à l'identifiant de
connecteur attribué par Windows. Limite connue : sans numéro de série EDID, deux unités identiques
connectées en même temps ne sont distinguées que par un suffixe arbitraire (`#2`, `#3`...),
annoncé à l'écran plutôt que deviné en silence. Chaque entrée porte :
- un label optionnel (prioritaire sur le nom EDID brut) ;
- un indicateur « à risque » (watchdog armé par défaut à la bascule, désactivable par écran) ;
- ses dernières résolution/fréquence connues.

Les scènes (`scenes.json`) référencent des identifiants du registre, jamais des noms de matériel.

## Données utilisateur

`%LOCALAPPDATA%\DisplayScenes\`
- `scenes.json`, `settings.json`, `displays.json` — état de l'utilisateur.
- `bin\DisplayScenes.Tray\`, `bin\DisplayScenes.App\` — binaires publiés (emplacement
  d'installation stable, distinct des dossiers `bin\` de développement sous `src\`).

Raccourci de lancement : menu Démarrer → « Scenes decrans ». Démarrage automatique au boot
réglable dans l'app (Réglages).

## Build et publication

```powershell
dotnet build src\DisplayScenes.sln

dotnet publish src\DisplayScenes.Tray -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
dotnet publish src\DisplayScenes.App  -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

Puis copier le contenu de chaque `bin\Release\net8.0-windows\win-x64\publish\` vers
`%LOCALAPPDATA%\DisplayScenes\bin\DisplayScenes.Tray\` / `bin\DisplayScenes.App\`.

## Points techniques à connaître

- Les écrans sont résolus par **identité EDID** via le registre (`DisplayRegistry`), jamais par
  index `\\.\DISPLAYn` ni par nom codé en dur.
- **Une scène impose** la place, la résolution et la fréquence de chaque écran, qu'il soit déjà
  allumé ou non (`ScenePlanner`, sans aucun appel Windows, donc testé sans matériel). Les places
  passent toujours par le solveur de disposition : ce qui part vers Windows est une disposition
  valide, écran principal en (0, 0), même si un écran de la scène manque.
- Un écran déjà allumé dans le mode voulu garde ses réglages tels quels ; seule sa place change.
- Une scène est « active » quand l'état réel est exactement celui qu'elle demanderait.
- Limite connue : l'orientation (écran en portrait) n'est pas décrite par une scène et n'a été
  essayée sur aucun écran réel.
- Un écran déclaré mais non détecté est **ignoré, pas une erreur** : la scène s'applique quand même
  pour le reste, annoncé (jamais silencieux). Aucun principal valide déclaré → le moteur en choisit
  un automatiquement, annoncé aussi.
- Chaque application de scène utilise `saveToDatabase: true` : la configuration est écrite dans la
  base persistante de Windows (par jeu d'écrans exact, identifié par un hash EDID), donc elle
  survit à un redémarrage sans action de l'app.
- Le mode « préféré » annoncé par un écran n'est pas toujours le meilleur (un téléviseur peut
  annoncer 30 Hz alors qu'il affiche du 60 Hz) : « automatique » veut dire la résolution préférée
  à la fréquence la plus haute connue pour elle (`ModeCatalog`).
- Filet de sécurité, en un seul exemplaire (`SceneEngine`) : avant une bascule, l'état réel des
  écrans et de l'audio est gardé ; si la bascule peut laisser sans image (aucun écran ne reste
  allumé tel quel, ou elle allume, éteint ou change de mode un écran marqué « à risque ») et
  qu'elle n'est pas confirmée, on revient à cet état. Désactivable par écran (page Écrans) ou par
  scène (réglages avancés de l'éditeur, dernière option).
- Audio : appels directs à Windows (`WindowsAudioOutputs`), sans bibliothèque. Seule la sortie de
  lecture par défaut change, jamais le périphérique de communication. La sortie audio d'un écran
  n'existe qu'une fois l'écran allumé : après un changement d'écrans, la scène attend sa sortie
  jusqu'à 5 secondes (durée choisie, pas mesurée). Une sortie introuvable ou un refus de Windows
  est annoncé, et n'empêche ni la bascule des écrans ni le retour en arrière.
- Une scène est « active » quand l'appliquer ne changerait rien : écrans en place et sa sortie
  audio déjà par défaut. Changer le son de la scène active (carte ou éditeur) change le son tout
  de suite.
- Pour la sortie audio d'un écran (HDMI, DisplayPort), Windows donne le fabricant et le modèle de
  l'écran : une scène ne se voit pas proposer le son d'un écran qu'elle éteint. Deux écrans
  identiques ne se distinguent pas ; dans le doute, la sortie reste proposée.
- Panneau NVIDIA « Configurer plusieurs affichages » : compatible, même base Windows. NVIDIA
  Surround/Mosaic : à éviter, crée une topologie concurrente.

## Non fait, volontairement

- HDR et profondeur de couleur/chroma : pas exposés dans l'éditeur tant qu'ils ne sont pas
  réellement appliqués par le moteur (pas de réglage inerte qui ne fait rien en silence).
- « Masquer les sorties virtuelles (Parsec) » et « Application par étapes » : retirés des
  Réglages (V2.1) tant qu'ils ne font rien de réel — mieux vaut l'absence du réglage que le
  réglage qui ne change rien en silence.
