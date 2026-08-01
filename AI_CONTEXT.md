# Contexte du projet — Warden (fork WindowsGSM)

Ce document existe pour qu'un autre modèle IA (ou une autre session) puisse reprendre ce projet sans qu'on ait à tout ré-expliquer. Tiens-le à jour à chaque changement significatif : quand une phase avance, coche-la et documente les décisions/pièges rencontrés.

## Le projet, en une phrase

Fork de [WindowsGSM](https://github.com/WindowsGSM/WindowsGSM) (gestionnaire de serveurs de jeu Windows, WPF/.NET) qu'on migre vers .NET 8 pour y intégrer directement un bot Discord moderne (slash commands, boutons, embeds), afin de remplacer une architecture à deux bots (WindowsGSM + un bot panel Node.js séparé qui relayait des commandes texte via un salon Discord partagé) par une seule application.

## Pourquoi cette migration

- Le bot Discord natif de WindowsGSM (`DiscordBot/Bot.cs` + `Commands.cs`) tourne sur **Discord.Net 2.2.0**, parsing de texte brut (`!wgsm start ...`), pas de slash commands/boutons.
- **Discord.Net a abandonné le support de .NET Framework à partir de la version 3.19** (vérifié via l'API NuGet — dernière version compatible net472 : 3.18.0).
- Plutôt que de figer le projet sur une vieille version de Discord.Net, l'utilisateur a choisi de migrer tout le projet vers **.NET 8 (net8.0-windows)** — socle pérenne, futures updates Discord.Net possibles, et de meilleures perfs (l'utilisateur veut aussi travailler l'optimisation serveur plus tard).
- Contrainte importante : l'utilisateur est **débutant**, teste exclusivement via **F5 (Debug) dans Visual Studio**. Ne jamais lui faire tester un build Release avant validation complète.

## Repo / branches

- Remote GitHub : `Lucky12348/Warden-WindowsGSM` (fork du repo upstream `WindowsGSM/WindowsGSM`).
- `main` = branche par défaut, stable, reflète l'état du fork avant la migration .NET 8 (identique à l'upstream au moment du fork).
- `migrate/net8` = branche de travail active pour toute la migration + le futur bot. **C'est ici que tout se passe.**
- `master` a été supprimée (locale + remote) après renommage vers `main`.
- Deux projets dans la solution : `WindowsGSM` (l'app) et `WindowsGSM-Plugin-Development` (petit outil dev annexe pour tester des plugins localement, sans rapport avec le bot).

## Où on en est — État des phases

### ✅ Phase 0 — Filet de sécurité
Branche `migrate/net8` créée à partir de `main`.

### ✅ Phase 1 — Migration runtime .NET Framework 4.7.2 → net8.0-windows
**Build validé avec le vrai MSBuild de Visual Studio** (pas juste `dotnet build`, qui échoue sur la résolution COM — voir Pièges ci-dessous). 0 erreur.

Fichiers modifiés :
- `WindowsGSM/WindowsGSM.csproj` + `WindowsGSM-Plugin-Development/WindowsGSM-Plugin-Development.csproj` : réécrits en SDK-style, `TargetFramework=net8.0-windows`, `UseWPF`+`UseWindowsForms=true`. Tous les vieux packages de compatibilité BCL (System.Buffers, System.Memory, System.Collections.Immutable, Microsoft.Bcl.AsyncInterfaces, NETStandard.Library, System.Linq.Async, System.Interactive.Async, etc.) supprimés — obsolètes sous net8.
- `packages.config` supprimés des deux projets (remplacés par `<PackageReference>`).
- `Program.cs` : tout le bloc d'extraction runtime (MahApps.Metro.dll, roslyn.zip, Newtonsoft.Json.dll depuis des ressources embarquées) + le handler `AssemblyResolve` **supprimés**. Obsolètes — SDK-style copie nativement les dépendances dans le dossier de sortie.
- `App.config` : sections `<system.codedom>` et `<system.web>` retirées (vestiges Framework). Gardé `<appSettings key="SendKeys" value="SendInput">` (toujours lu par `System.Windows.Forms.SendKeys` sous net8).
- `Functions/JavaHelper.cs` : `UseShellExecute = true` ajouté explicitement sur le `ProcessStartInfo` de l'installeur JRE (le défaut change entre Framework et .NET Core+).
- **LiveCharts → LiveCharts2** (`LiveChartsCore.SkiaSharpView.WPF`) : `MainWindow.xaml` (contrôle `lvc:CartesianChart`) et `MainWindow.xaml.cs` (`Refresh_DashBoard_LiveChart()`) réécrits contre la nouvelle API (`ColumnSeries<int>`, `Axis`, `ObservableCollection<ISeries>`). L'ancien package (0.9.7) est abandonné, aucune build net8.
- **`Functions/PluginManagement.cs` — compilateur de plugins réécrit en Roslyn natif** (`Microsoft.CodeAnalysis.CSharp` + `Basic.Reference.Assemblies.Net80`), remplaçant `CSharpCodeProvider`/`Microsoft.CodeDom.Providers.DotNetCompilerPlatform` (package Framework-only, aucune build net8). **Cette étape a dû être fusionnée dans la Phase 1** (plutôt que faite séparément comme prévu initialement) parce que le code ne compilait pas du tout tant que ce remplacement n'était pas fait — ce n'était pas optionnel.
- COM interop (pare-feu Windows, `WindowsFirewall.cs`) : fonctionne tel quel sous SDK-style, validé par le build complet.

Packages retenus (versions vérifiées compatibles entre elles et avec net8.0-windows via l'API NuGet, pas devinées) :
```
Discord.Net.{Commands,Core,Rest,Webhook,WebSocket}  2.2.0   (upgrade prévu Phase 3)
ControlzEx                                          5.0.2   (contrainte par MahApps.Metro 2.4.11 : [4.4.0, 6.0.0))
MahApps.Metro                                       2.4.11
Microsoft.Xaml.Behaviors.Wpf                        1.1.142
LiveChartsCore.SkiaSharpView.WPF                    2.0.5
SharpZipLib                                         1.4.2
NCrontab.Signed                                     3.4.0
Newtonsoft.Json                                     13.0.4
System.Management                                   10.0.10
Microsoft.CodeAnalysis.CSharp                       4.14.0
Basic.Reference.Assemblies.Net80                    1.8.10
```

**Diff pas encore commit** — tout ce qui précède est dans le working tree de `migrate/net8`, pas encore de commit git dessus. À faire au prochain point de passage.

### ⏳ Phase 3 — Upgrade Discord.Net 2.2.0 → 3.x (pas commencée)
Bump des packages `Discord.Net.*` vers la dernière 3.x, en gardant `Bot.cs`/`Commands.cs` (ancien bot texte) fonctionnellement inchangés — corriger seulement les renommages d'API mineurs. **Point d'attention majeur** : Discord.Net 3.x exige de déclarer explicitement les `GatewayIntents` (dont `MessageContent`) dans `DiscordSocketConfig`, ce qui n'existait pas en 2.2.0 — sans ça, le bot cessera de recevoir le contenu des messages malgré l'intent déjà activé côté Developer Portal.

Vérification : F5, l'ancien bot texte se reconnecte avec le token de test, `!wgsm check`/`list`/`start <id>` fonctionnent comme avant.

### ⏳ Phase 4 — Nouveau bot slash commands / panel (pas commencée, le vrai objectif)
Remplacer `Commands.cs` (parsing texte) par `Discord.Net.Interactions` (slash commands + boutons + embeds), branché **directement** sur le code de gestion des serveurs existant (`MainWindow`/`GameServer`), sans relais vers un second bot. Reproduire l'UX du bot Node.js précédent (panels avec boutons start/stop/restart/update/info, backups, watcher d'alertes, réglages par serveur).

**Décision confirmée avec l'utilisateur** : garder le système de permission actuel (`DiscordBot/Configs.cs` + `adminIDs.txt` : IDs Discord autorisés + liste de serveurs par admin), PAS de migration vers les permissions natives Discord.

Sous-étapes suggérées (chacune vérifiable en F5 avant la suivante) :
1. Ajouter `Discord.Net.Interactions`, brancher `InteractionService` en parallèle du bot texte existant, valider avec une commande `/ping` triviale.
2. Construire le panel par serveur (embed + boutons Start/Stop/Restart/Update/Info via `ActionRowBuilder`).
3. Ajouter backups, alertes, réglages, un groupe de commandes à la fois.
4. Une fois la parité confirmée manuellement, supprimer le parsing texte de `Commands.cs` et le package `Discord.Net.Commands`.

## Pièges déjà rencontrés (pour ne pas se refaire avoir)

- **`dotnet build` échoue sur ce projet** (`MSB4803: ResolveComReference n'est pas supporté dans la version .NET Core de MSBuild`) à cause de la `<COMReference>` (pare-feu Windows). C'est normal et n'affecte PAS Visual Studio (qui utilise le vrai MSBuild.exe). Pour valider un build depuis un terminal/CLI, utiliser le MSBuild complet, pas `dotnet build` :
  `"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" WindowsGSM.csproj -v:q`
- **`Basic.Reference.Assemblies.Net80`** : l'API réelle est `Basic.Reference.Assemblies.Net80.References.All` (une collection), PAS `ReferenceAssemblies.Net80` (exemple trouvé en ligne qui s'est avéré faux pour cette version du package).
- **Ambiguïté LINQ `.Append()`** : Discord.Net 2.2.0 tire `System.Linq.Async`/`System.Interactive.Async` en dépendance transitive, qui injecte `AsyncEnumerable.Append` dans le même namespace `System.Linq` que `Enumerable.Append` — ça casse la résolution d'extension method sur de simples `IEnumerable<T>.Append(...)`. Contournement : construire la liste avec `new List<T>(source) { item1, item2 }` plutôt que des `.Append()` chaînés.
- **MahApps.Metro 2.4.11 ne déclare officiellement que net472/.NETCoreApp3.1** dans son nuspec (pas de groupe net8.0-windows explicite), mais fonctionne très bien en pratique sous net8.0-windows — c'est un cas connu/répandu dans l'écosystème WPF, pas un bug.
- **Ne pas deviner les versions de packages** : à chaque fois qu'un doute existe, interroger l'API NuGet (`https://api.nuget.org/v3/registration5-gz-semver2/<id>/<version>.json` → suivre `catalogEntry` → lire `dependencyGroups`) plutôt que de supposer une version "logique". Ça a évité plusieurs allers-retours inutiles pendant cette migration.

## Plugin Icarus

Le jeu ICARUS n'est **pas** un jeu supporté nativement par WindowsGSM (absent de `GameServer/`). Le support vient d'un plugin communautaire externe : [BizakDaTroll/WindowsGSM.Icarus](https://github.com/BizakDaTroll/WindowsGSM.Icarus), déjà packagé au bon format (dossier `Icarus.cs/` avec `Icarus.cs` + `Icarus.png` + `author.png`). Copié dans `WindowsGSM/bin/Debug/net8.0-windows/plugins/Icarus.cs/` (dossier de build, pas suivi par git — à recopier après un `Clean Solution`). **Décision : ne pas le porter dans `GameServer/` en natif** — il est activement maintenu en amont, autant garder le bénéfice des futurs correctifs via le système de plugin (qu'on vient justement de moderniser en Phase 1/2).

## Comment tester (rappel pour toute IA qui reprend)

1. Utilisateur débutant → toujours guider pas à pas, jamais de build Release avant validation F5 complète.
2. Un bot Discord de **test** est déjà configuré (token séparé de la prod), invité sur un serveur Discord de test, avec **Message Content Intent** activé côté Developer Portal (obligatoire, sinon le bot texte reçoit des messages vides).
3. Configuration du bot dans l'app : onglet Settings de WindowsGSM (pas besoin d'éditer les fichiers `configs/discordbot/*.txt` à la main).
4. F5 dans Visual Studio pour tout tester, breakpoints fonctionnels, pas besoin de compiler un exe.
