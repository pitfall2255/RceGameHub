# RCE Game Hub

Onofficiële fan-app (Windows) voor de games die Real Civil Engineer op YouTube speelt. C# WPF, .NET 10, zelfde basis als RaceSim Garage.

## Wat de app doet

- **Games**: alle games uit `games.json`, plus games die de app zelf in de videofeed vindt. Met cover, prijs, korting, speeltijd en een startknop als de game op de pc staat (Steam of Epic).
- **Video's**: de nieuwste video's, gekoppeld aan de game. Een klik opent YouTube.
- **Nieuws**: Steam-aankondigingen van die games.
- **Links**: zijn kanalen, community en winkel.

## Hoe een video aan een game wordt gekoppeld

RCE zet de game als hashtag onder elke video (`#dirttown`). De app:

1. zoekt de hashtag op in de bekende games (`Key` en `Aliases`);
2. zoekt anders de losse woorden terug in de titel of beschrijving ("Dirt Town") en zoekt die naam op Steam. Alleen een exacte naam telt;
3. neemt de game zonder Steam-pagina op als hij daar niet staat, en zoekt na drie dagen opnieuw.

Gaat een koppeling mis, zet de game dan met de juiste hashtag in `games.json`.

## Bronnen

Alles zonder sleutel of account: YouTube RSS (`feeds/videos.xml`), Steam `storesearch`, `IStoreBrowseService/GetItems` en `ISteamNews`.

De YouTube-feed geeft alleen de laatste 15 video's. De app bewaart wat hij heeft gezien, dus de lijst groeit vanzelf. Van games met een `Playlist` in `games.json` komen ook 15 oudere afleveringen mee.

## Bouwen

```powershell
dotnet publish -c Release -o publish
```

Installer (Inno Setup 6, per gebruiker, zonder beheerdersrechten), na het publiceren:

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\RceGameHub.iss
```

Het versienummer komt uit `<Version>` in het csproj; verhoog dat bij elke release.

Gegevens staan in `%APPDATA%\RceGameHub` (`state.json`, `img`, `fouten.log`). Taal volgt Windows (Nederlands of Engels); testen met `--lang=nl`. Met de omgevingsvariabele `RCEGAMEHUB_DATA` gebruikt de app een andere gegevensmap. Een extra taal toevoegen: `Lang\xx.txt`.
