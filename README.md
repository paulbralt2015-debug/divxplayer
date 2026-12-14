# DivX Operational Player — version modernisée

Réécriture de l'interface de **DivX Operational Player 1.2** (Gromkov's Software, 2001-2003) en C# / WinForms,
avec l'ajout d'un vrai **mode plein écran**.

## Moteur vidéo et audio : inchangé

Le programme d'origine lit les médias avec le contrôle **Windows Media Player 6.4** (`msdxm.ocx`, DirectShow).
Cette version héberge **exactement le même contrôle** (CLSID `22D6F312-B0F6-11D0-94AB-0080C74C7E95`) :
les codecs, le décodage et le rendu sont donc ceux de l'original. Seule l'interface autour change.

## Plein écran

| Action | Raccourci |
|---|---|
| Basculer en plein écran | `F11`, `Alt+Entrée`, bouton ⛶ |
| Quitter le plein écran | `Échap` |
| Plein écran automatique au lancement d'une lecture | menu *Options* |
| Masquer les commandes en plein écran (réapparaissent au mouvement de la souris) | menu *Options* |

## Autres raccourcis

`Espace` lecture/pause · `S` stop · `←` `→` ±10 s · `↑` `↓` volume · `M` muet · `PgPréc` `PgSuiv` piste précédente/suivante · `F9` liste de lecture · `Ctrl+O` ouvrir.
Glisser-déposer de fichiers possible (avec `Maj` : ajout à la liste).

## Compilation

La compilation se fait automatiquement sur GitHub Actions (onglet **Actions**) à chaque push sur `main` ;
l'exécutable est publié dans **Releases → Dernière version** (`DivXPlayerModern.zip`).

En local (Windows, SDK .NET 8 ou Visual Studio) :

```
dotnet publish DivXPlayerModern.csproj -c Release -o out
```

## Prérequis d'exécution

Le moteur d'origine `msdxm.ocx` doit être présent et enregistré (application 32 bits) :

```
regsvr32 %windir%\SysWOW64\msdxm.ocx
```

(à lancer dans une invite de commandes administrateur). Le programme l'indique s'il est introuvable.

## Non repris de l'original

Skins bitmap, assistant d'extraction/fusion (VideoWriter) et enregistrement des types de fichiers :
cette version se concentre sur la lecture et le plein écran.
