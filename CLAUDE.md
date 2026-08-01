# Instructions pour Claude Code sur ce repo

Avant toute chose, lis **[AI_CONTEXT.md](AI_CONTEXT.md)** à la racine du repo : il contient le contexte complet du projet (pourquoi cette migration, où on en est, ce qui reste à faire, les pièges déjà rencontrés). Garde-le à jour à chaque avancée significative.

Rappels rapides :
- Branche de travail active : `migrate/net8` (pas `main`).
- Utilisateur débutant : toujours guider pas à pas, ne jamais faire tester un build Release avant validation F5 complète dans Visual Studio.
- Pour valider un build depuis un terminal (sans Visual Studio ouvert), utiliser le vrai MSBuild, pas `dotnet build` (voir AI_CONTEXT.md, section Pièges) :
  `"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" WindowsGSM\WindowsGSM.csproj -v:q`
