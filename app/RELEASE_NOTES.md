Native App für Windows und macOS – kein Node.js mehr nötig.

**Download**
- Windows: `ma2apcmini-…-windows-x64.zip` entpacken, `ma2apcmini.exe` starten. Beim ersten Start zeigt Windows evtl. „Der Computer wurde durch Windows geschützt“ → *Weitere Informationen* → *Trotzdem ausführen* (die App ist noch nicht signiert).
- Mac (Apple Silicon): `…-macos-arm64.zip`, Mac mit Intel: `…-macos-x64.zip`. Entpacken, `ma2apcmini.app` in *Programme* ziehen und starten. Die App ist noch nicht notarisiert: beim ersten Start blockt macOS sie, dann *Systemeinstellungen → Datenschutz & Sicherheit* → **„Trotzdem öffnen“**. Fragt macOS nach „Lokales Netzwerk“: erlauben, sonst erreicht die App die grandMA2 nicht.

**Was sie kann**
- Erkennt APC mini und APC mini mk2 selbst und zeigt das Gerät als Live-Abbild mit denselben LED-Farben.
- Pads, Tasten und Fader im Abbild sind anklickbar – das geht an die MA wie ein echter Tastendruck (auch ganz ohne Gerät).
- Alle Einstellungen im Fenster: IP, Benutzer, Bereich (Wing 1/2/3, volles Raster, Fader 16–24), Seitenwahl, Farben, Gerät/MIDI-Port.
- Läuft mit Symbol neben der Uhr weiter (grün/gelb/rot), optional Start mit dem Computer.
- Verbindet sich nach jedem Ausfall von MA oder APC selbst neu (Logik aus 2.3.0).
- Demo ohne Pult: mit `--demo` starten (`ma2apcmini.exe --demo`).

Die Node-Version (2.3.0) bleibt im Repo und funktioniert weiter.
