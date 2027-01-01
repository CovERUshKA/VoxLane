[English](../../README.md) · [Русский](../../README.ru.md) · [Deutsch](README.de.md) · [Español](README.es.md) · **Français** · [Português (BR)](README.pt-BR.md) · [Українська](README.uk.md) · [简体中文](README.zh-CN.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

# VoxLane

Utilisez votre téléphone Android comme micro sous Windows et écoutez le son du PC dans les écouteurs connectés au téléphone. Les deux flux passent simultanément par votre réseau local. Toutes les fonctions sont gratuites, sans compte ni abonnement.

Les applications Windows et Android et le site web reprennent la langue du système. Vous pouvez aussi choisir le français, l’anglais, le russe, l’ukrainien, l’allemand, l’espagnol, le portugais du Brésil, le japonais, le coréen ou le chinois simplifié.

[Site web](https://coverushka.github.io/VoxLane/?lang=fr) · [Dernière version](https://github.com/CovERUshKA/VoxLane/releases/latest) · [API publique](../../SDK/README.md) · [Guide de compilation](../Build.md)

<img src="../../docs/assets/screens/fr/windows.png" width="72%" alt="Réglages du micro et envoi du son stéréo au téléphone dans VoxLane pour Windows"> <img src="../../docs/assets/screens/fr/android.png" width="23%" alt="Connexion et choix du micro dans VoxLane pour Android">

**Apparence.** Choisissez le thème en haut de l’application ou du site. L’écran suit le système, le soleil active le thème clair et la lune le thème sombre. Chaque application et le navigateur enregistrent leur propre choix. Sur Android, touchez l’icône du thème en haut de l’écran ou ouvrez le réglage près des mises à jour.

## Téléchargements

| Appareil | Fichier à choisir |
| --- | --- |
| Windows 10 ou 11 x64 | [Setup (VoxLane-Setup.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane-Setup.exe) ou [Version portable (VoxLane.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.exe). Les deux incluent .NET, le programme d’installation Android et l’effet audio du micro. |
| Android 8 ou version ultérieure | [Télécharger l’APK](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.apk) |
| Développement | [SharedMic SDK et exemples](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SharedMic-SDK.zip) |

**Installation sous Windows.** Exécutez `VoxLane-Setup.exe`, choisissez le dossier d’installation et suivez les étapes de l’assistant. Pour la version portable, ouvrez directement `VoxLane.exe`.

Les fichiers Windows ne sont pas signés numériquement. Dans PowerShell, comparez l’empreinte SHA-256 obtenue avec `Get-FileHash .\VoxLane-Setup.exe -Algorithm SHA256` aux [sommes de contrôle de la version](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SHA256SUMS.txt). Si vous avez installé VoxLane avec un fichier MSI, utilisez la fonction de mise à jour de l’application. Les versions de test produites par l’intégration continue utilisent une clé de signature Android temporaire.

## Mises à jour à partir de la version 1.1

Si vous utilisez la version 1.0, téléchargez la dernière version pour Windows et Android sur la [page des versions](https://github.com/CovERUshKA/VoxLane/releases/latest) et installez les deux applications manuellement.

Chaque application recherche ensuite les mises à jour 15 secondes après le lancement, puis toutes les 6 heures tant qu’elle reste ouverte. Sur le PC, cliquez sur **Mises à jour**. Sur Android, touchez le numéro de version sous **VoxLane**. Vous pouvez y désactiver la recherche automatique, lancer une vérification et démarrer le téléchargement. Déconnectez le téléphone du PC avant l’installation, puis confirmez celle-ci sur chaque appareil.

## Première connexion

1. Ouvrez VoxLane sur le PC et connectez le téléphone au même réseau de confiance. Le PC peut être relié par Ethernet. Si le pare-feu Windows vous demande une autorisation, accordez-la pour le réseau privé.
2. **Choisissez l’entrée du jeu.** Sous **Micro dans le jeu**, choisissez l’entrée **APO** d’un micro équipé de MixDeckMic v2. Pour configurer l’effet, ouvrez **Réglages APO → Choisir le micro et gérer l’APO**. Sélectionnez le même périphérique d’enregistrement dans le jeu. Si VB-CABLE est déjà installé et que vous souhaitez transmettre uniquement le son du téléphone, sélectionnez **CABLE Output** dans VoxLane et dans le jeu.
3. Connectez les écouteurs au téléphone. Pour conserver le son stéréo, choisissez **Téléphone** dans la rubrique **Micro**. Si vous voulez entendre le PC, activez **Son de Windows** sur Android avant de vous connecter.
4. Dans l’application Android, touchez **Scanner le code QR**. Scannez le code affiché sur [l’écran de jumelage](../../docs/assets/screens/fr/pairing.png) de votre PC. Touchez **Se connecter** et autorisez l’accès au micro. Utilisez le code actuellement affiché sur votre PC. Les captures d’écran ne contiennent que des exemples.
5. Sur le PC, sous **Audio Windows**, sélectionnez la sortie utilisée par le jeu et activez l’interrupteur. Tous les sons de cette sortie, y compris les notifications, sont également transmis au téléphone. La sortie d’origine reste active.

Utilisez des écouteurs pour éviter l’effet Larsen entre les haut-parleurs du PC et le micro du téléphone.

Sous Android 12 ou version ultérieure, choisissez **Téléphone** ou **Bluetooth** avant ou pendant la session. Autorisez les appareils à proximité et activez les appels pour le casque. Si le casque se déconnecte, VoxLane utilise le micro et le haut-parleur du téléphone sans perdre la connexion au PC. Le micro coupé reste coupé. Le casque est repris à la reconnexion sauf si vous avez choisi Téléphone. Pour la stéréo, utilisez le micro du téléphone.

## Connexion en un geste depuis Android (facultatif, 1.3.0)

1. Déconnectez le téléphone, puis ouvrez les **Paramètres** de VoxLane sous Windows. Activez **Lancer à l’ouverture de session Windows** et **Réduire dans la zone de notification**. Dans **Connexion rapide**, choisissez **Créer un code QR** pour obtenir un code distinct.
2. Dans VoxLane sur Android, touchez **Scanner le code QR**, scannez ce code et choisissez **Mémoriser le PC**. Pour les Galaxy Buds, sélectionnez sur le PC la sortie audio du jeu, activez **Transmettre l’audio Windows** dans les paramètres du téléphone enregistré sur le PC et **Son de Windows** sur Android.
3. Touchez **Se connecter**, accordez les autorisations et déconnectez-vous. Touchez **Ajouter aux réglages rapides** (Android 13+) ou modifiez les réglages rapides pour y ajouter VoxLane. Touchez la tuile pour vous connecter et déverrouillez le téléphone si nécessaire. Touchez-la à nouveau pour vous déconnecter.

Gardez le code secret. Si l’adresse IP du PC change, scannez à nouveau le code des paramètres du PC. Vous pouvez aussi y choisir **Révoquer l’accès**. Pour quitter VoxLane, faites un clic droit sur son icône dans la zone de notification et choisissez **Quitter**.

## Avec MixDeck

VoxLane et [MixDeck 1.3 ou version ultérieure](https://github.com/CovERUshKA/MixDeck/releases/latest) s’installent séparément. Fermez les anciennes versions de MixDeck qui ne gèrent qu’un seul client. Si l’effet v2 est déjà configuré, laissez-le en place. Lancez les deux applications sous le même compte Windows, avec le même niveau de privilèges, de préférence sans droits d’administrateur.

Dans MixDeck, activez **Envoyer au micro** et **Atténuation auto**. Le détecteur analyse la voix du téléphone après les réglages de gain et de **Seuil de bruit** de VoxLane, avant que MixDeck n’applique le réglage **Voix pendant la lecture**. Ajustez **Baisse du volume musical** et **Seuil de détection de la voix** dans MixDeck. Quand le téléphone ne capte aucune voix, l’effet peut encore réagir au micro d’origine. Le volume de la musique que vous écoutez sur le PC se règle séparément.

**Quand vous coupez le micro.** `Ctrl+Alt+M` coupe ou réactive uniquement la voix du téléphone. Les autres sources peuvent rester audibles. Même si vous avez désactivé **Inclure le micro d’origine**, celui-ci redevient audible dès que vous coupez le micro du téléphone ou déconnectez le téléphone. Pour couper toutes les sources, désactivez l’entrée du micro dans le jeu.

## Un effet partagé entre plusieurs applications

Dans une même session Windows, jusqu’à 16 sources locales peuvent envoyer du son au mixeur commun par un canal nommé réservé à l’utilisateur actuel. VoxLane et MixDeck peuvent lancer automatiquement le processus auxiliaire. Il s’arrête peu après la déconnexion de la dernière source. Le SDK permet d’envoyer du son PCM et de consulter l’état et les niveaux. Les applications clientes n’ont pas accès au signal brut du micro.

- [Prise en main, paquet NuGet et C#](../../SDK/README.md)
- [Exemple Python](../../SDK/samples/python/tone.py) · [Protocole](../../SDK/PROTOCOL.md) · [Licence MIT du SDK](../../SDK/LICENSE)

L’effet nécessite une entrée d’enregistrement compatible et active, avec les effets audio Windows activés. Si le pilote occupe déjà l’emplacement prévu pour l’effet, le traitement peut être impossible. La capture brute et certains modes exclusifs peuvent également le contourner. La configuration préserve les effets tiers existants.

Toute modification de l’APO exige une autorisation d’administrateur distincte et redémarre le service audio Windows. La désinstallation de VoxLane conserve l’effet partagé. Retirez-le dans ses réglages uniquement lorsque plus aucune application n’en a besoin.

## Pour aller plus loin

[Dépannage](../Setup.md) · [Sécurité et confidentialité](../../SECURITY.md) · [Compilation et tests](../Build.md) · [Mentions relatives aux composants](../../THIRD_PARTY_NOTICES.md) · [Historique des versions](../../CHANGELOG.md)
