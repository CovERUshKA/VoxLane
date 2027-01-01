[English](../../README.md) · [Русский](../../README.ru.md) · **Deutsch** · [Español](README.es.md) · [Français](README.fr.md) · [Português (BR)](README.pt-BR.md) · [Українська](README.uk.md) · [简体中文](README.zh-CN.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

# VoxLane

Nutzen Sie Ihr Android-Smartphone als Mikrofon für Windows und hören Sie den Spielton über die mit dem Smartphone verbundenen Kopfhörer. Beides funktioniert gleichzeitig im lokalen Netzwerk. Alle Funktionen sind kostenlos und ohne Konto oder Abo verfügbar.

Die Windows-App, die Android-App und die Website übernehmen die Systemsprache. Sie können auch selbst zwischen Deutsch, Englisch, Russisch, Ukrainisch, Französisch, Spanisch, brasilianischem Portugiesisch, Japanisch, Koreanisch und vereinfachtem Chinesisch wählen.

[Website](https://coverushka.github.io/VoxLane/?lang=de) · [Aktuelle Version](https://github.com/CovERUshKA/VoxLane/releases/latest) · [Öffentliche API](../../SDK/README.md) · [Aus dem Quellcode erstellen](../Build.md)

<img src="../../docs/assets/screens/de/windows.png" width="72%" alt="VoxLane für Windows mit Mikrofonreglern und Stereoübertragung zum Smartphone"> <img src="../../docs/assets/screens/de/android.png" width="23%" alt="VoxLane für Android mit Verbindungseinstellungen und Mikrofonauswahl">

**Design.** Oben in der App und auf der Website lässt sich das Design wählen. Der Monitor übernimmt die Systemeinstellung, die Sonne steht für hell und der Mond für dunkel. Apps und Browser speichern die Auswahl getrennt. Unter Android tippen Sie oben auf das Designsymbol oder öffnen die Designauswahl neben den Updates.

## Downloads

| Gerät | Passender Download |
| --- | --- |
| Windows 10 oder 11, x64 | [Setup (VoxLane-Setup.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane-Setup.exe) oder [portable Version (VoxLane.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.exe). Beide enthalten .NET, die Android-Installationsdatei und den Mikrofoneffekt. |
| Android ab Version 8 | [APK herunterladen](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.apk) |
| Für Entwickler | [SharedMic SDK mit Beispielen](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SharedMic-SDK.zip) |

**Windows-Installation.** Starten Sie `VoxLane-Setup.exe`, wählen Sie den Installationsordner und folgen Sie dem Assistenten. Für die portable Version starten Sie `VoxLane.exe` direkt.

Die Windows-Dateien sind nicht digital signiert. Vergleichen Sie den SHA-256-Wert des PowerShell-Befehls `Get-FileHash .\VoxLane-Setup.exe -Algorithm SHA256` mit den [Prüfsummen der Veröffentlichung](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SHA256SUMS.txt). Wenn Sie VoxLane per MSI installiert haben, nutzen Sie die Updatefunktion der App. Für Android-Testversionen aus der automatischen Build-Pipeline wird jeweils ein temporärer Signaturschlüssel verwendet.

## Updates ab Version 1.1

Wenn Sie noch 1.0 nutzen, laden Sie die aktuelle Version für Windows und Android von der [Release-Seite](https://github.com/CovERUshKA/VoxLane/releases/latest) herunter und installieren Sie beide Apps von Hand.

Danach sucht jede App 15 Sekunden nach dem Start und anschließend alle 6 Stunden nach Updates, solange sie geöffnet ist. Klicken Sie am PC auf **Updates** oder tippen Sie auf Android auf die Versionsnummer unter **VoxLane**. Dort können Sie die automatische Suche ausschalten, selbst nach Updates suchen und den Download starten. Trennen Sie vor der Installation die Verbindung zum Smartphone und bestätigen Sie die Installation auf jedem Gerät.

## Erste Verbindung

1. Starten Sie VoxLane auf dem PC. Verbinden Sie das Smartphone mit demselben vertrauenswürdigen Netzwerk. Der PC kann per Ethernet angeschlossen sein. Falls die Windows-Firewall nachfragt, erlauben Sie den Zugriff im privaten Netzwerk.
2. **Legen Sie den Eingang für das Spiel fest.** Wählen Sie unter **Mikrofon im Spiel** den Eintrag **APO** für ein Mikrofon mit MixDeckMic v2. Bei der Ersteinrichtung öffnen Sie **APO einrichten → Mikrofon wählen und APO verwalten**. Wählen Sie im Spiel dasselbe Aufnahmegerät. Falls Sie nur den Ton vom Smartphone übertragen möchten und VB-CABLE bereits installiert ist, wählen Sie in VoxLane und im Spiel **CABLE Output**.
3. Verbinden Sie die Kopfhörer mit dem Smartphone. Wählen Sie in der Android-App unter **Mikrofon** die Option **Smartphone**, um den Spielton in Stereo zu hören. Schalten Sie **Windows-Audio** vor dem Verbinden ein.
4. Tippen Sie in VoxLane auf **QR-Code scannen**. Scannen Sie den Code auf dem [Verbindungsbildschirm](../../docs/assets/screens/de/pairing.png) Ihres PCs. Tippen Sie auf **Verbinden** und erlauben Sie den Mikrofonzugriff. Verwenden Sie den aktuellen Code Ihrer App. Die Abbildungen zeigen nur Beispieldaten.
5. Wählen Sie am PC unter **Windows-Audio** das Ausgabegerät des Spiels und aktivieren Sie den Schalter. Sämtliche Töne dieses Ausgangs, auch Benachrichtigungen, werden zusätzlich an das Smartphone gesendet. Der ursprüngliche Ausgang bleibt hörbar.

Verwenden Sie Kopfhörer, um Rückkopplungen zwischen PC-Lautsprechern und Smartphone-Mikrofon zu vermeiden.

Ab Android 12 können Sie vor oder während der Verbindung zwischen **Smartphone** und **Bluetooth** wechseln. Erlauben Sie den Zugriff auf Geräte in der Nähe und aktivieren Sie Anrufe für das Headset. Bei einer Trennung wechselt VoxLane zum Mikrofon und Lautsprecher des Smartphones. Die PC-Verbindung und die Stummschaltung bleiben erhalten. Bluetooth wird bei erneuter Verbindung wieder aktiv, sofern Sie nicht Smartphone gewählt haben. Für Stereo nutzen Sie das Smartphonemikrofon.

## Über die Android-Schnelleinstellungen verbinden (optional, 1.3.0)

1. Trennen Sie die Verbindung zum Smartphone. Öffnen Sie in VoxLane auf dem PC die **Einstellungen** und aktivieren Sie **Bei Windows-Anmeldung starten** und **In den Infobereich minimieren**. Wählen Sie unter **Schnellverbindung** die Option **QR-Code erstellen** für einen eigenen Code.
2. Tippen Sie in VoxLane auf dem Smartphone auf **QR-Code scannen**, scannen Sie diesen Code und wählen Sie **PC merken**. Für Galaxy Buds wählen Sie am PC den Audioausgang des Spiels, erlauben in den Einstellungen für das gespeicherte Smartphone **Windows-Audio übertragen** und aktivieren auf Android **Windows-Audio**.
3. Tippen Sie einmal auf **Verbinden**, erteilen Sie die Berechtigungen und trennen Sie die Verbindung. Wählen Sie **Schnelleinstellung hinzufügen** (Android 13+) oder fügen Sie VoxLane manuell in den Schnelleinstellungen hinzu. Zum Verbinden tippen Sie auf die Kachel und entsperren bei Bedarf das Smartphone. Erneutes Tippen trennt die Verbindung.

Halten Sie den Code geheim. Wenn sich die IP-Adresse des PCs ändert, scannen Sie den Code aus den PC-Einstellungen erneut. Dort können Sie auch **Zugriff entziehen** wählen. Zum Beenden klicken Sie mit der rechten Maustaste auf das Symbol im Infobereich und wählen **Beenden**.

## Zusammenspiel mit MixDeck

VoxLane und [MixDeck ab Version 1.3](https://github.com/CovERUshKA/MixDeck/releases/latest) lassen sich getrennt installieren. Beenden Sie ältere MixDeck-Versionen, die den Effekt nur allein verwenden können. Lassen Sie einen bereits eingerichteten v2-Effekt aktiv. Starten Sie beide Programme im selben Windows-Konto mit denselben Rechten, möglichst ohne Administratorrechte.

Aktivieren Sie in MixDeck **Ans Mikrofon** und **Auto-Ducking**. Die Spracherkennung wertet die Stimme nach der Verstärkung und dem **Noise Gate** in VoxLane aus, bevor der Regler **Stimme bei Musik** in MixDeck greift. Stellen Sie **Musik absenken** und **Sprachschwelle** in MixDeck ein. Wenn das Smartphone keinen Sprachton liefert, kann der Effekt weiterhin auf das ursprüngliche Mikrofon reagieren. Die Lautstärke der lokalen Musikwiedergabe ist separat regelbar.

**Was wird stummgeschaltet?** Mit `Ctrl+Alt+M` schalten Sie nur die Stimme vom Smartphone ein oder aus. Andere Quellen bleiben hörbar. Auch wenn **Ursprüngliches Mikrofon einmischen** deaktiviert ist, wird das ursprüngliche Mikrofon bei Stummschaltung oder Verbindungsabbruch wieder hörbar. Für vollständige Stille schalten Sie den Mikrofoneingang im Spiel stumm.

## Ein Effekt für mehrere Anwendungen

In einer Windows-Sitzung können bis zu 16 lokale Quellen über eine Named Pipe des aktuellen Benutzers Audio an den gemeinsamen Mixer senden. VoxLane und MixDeck können den Hilfsprozess automatisch starten. Er beendet sich kurz nach dem Trennen der letzten Quelle. Über das SDK senden Anwendungen PCM-Audio und lesen Status und Pegel aus. Sie erhalten keine Rohdaten des Mikrofons.

- [Einstieg, NuGet-Paket und C#](../../SDK/README.md)
- [Python-Beispiel](../../SDK/samples/python/tone.py) · [Protokoll](../../SDK/PROTOCOL.md) · [MIT-Lizenz des SDK](../../SDK/LICENSE)

Der Effekt benötigt ein kompatibles, aktives Aufnahmegerät mit eingeschalteten Windows-Audioeffekten. Ein bereits belegter Effektplatz, die Aufnahme von Rohdaten und bestimmte exklusive Aufnahmemodi können die Verarbeitung verhindern. Bei der Einrichtung werden bestehende Effekte anderer Anbieter beibehalten.

Änderungen am APO erfordern eine gesonderte Administratorbestätigung und starten den Windows-Audiodienst neu. Bei der Deinstallation von VoxLane bleibt der gemeinsame Effekt erhalten. Entfernen Sie ihn über die APO-Einstellungen erst dann, wenn keine andere Anwendung ihn mehr benötigt.

## Weitere Informationen

[Fehlerbehebung](../Setup.md) · [Sicherheit und Datenschutz](../../SECURITY.md) · [Build und Tests](../Build.md) · [Hinweise zu Komponenten](../../THIRD_PARTY_NOTICES.md) · [Versionsverlauf](../../CHANGELOG.md)
