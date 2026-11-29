# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Donnez les périphériques USB d’un hôte Windows Hyper-V à vos machines virtuelles — depuis une seule fenêtre simple.

## ⚠️ Utilisation à vos risques et périls

Le programme apporte de vrais changements à l’hôte : il met des disques USB hors ligne et les attribue à des VM, partage des périphériques USB sur le réseau (TCP 3240), modifie des règles de pare-feu et crée des tâches planifiées exécutées en tant que SYSTEM.

- Sauvegardez les données des disques que vous attribuez.
- Essayez-le d’abord sur un hôte ou une VM non critique.

Le logiciel est fourni « tel quel », sans aucune garantie. L’auteur n’est pas responsable des pertes de données, interruptions de service ou autres dommages résultant de son utilisation. Voir [LICENSE](LICENSE).

## Ce qu’il fait

- **Disques et clés USB → passthrough.** Le disque est mis hors ligne sur l’hôte et ajouté à la VM comme disque SCSI. Fonctionne avec tout invité (Windows, Linux, Home Assistant OS) sans logiciel dans la VM. La VM peut être en marche.
- **Tous les autres périphériques USB → USB/IP.** Dongles de licence, clés Zigbee/Z-Wave, adaptateurs série, etc. sont partagés via le réseau avec [usbipd-win](https://github.com/dorssel/usbipd-win). Le programme fournit les commandes prêtes à copier pour la VM.
- **Affectations permanentes.** Les disques sont reconnus par leur numéro de série et retournent dans la même VM après un redémarrage, une coupure de courant ou un rebranchement — même si la numérotation change.
- **Fonctionne en arrière-plan.** Démarrage optionnel avec Windows dans la zone de notification, actualisation automatique quand vous branchez ou débranchez un USB.
- **12 langues** + vos propres traductions.

## Prérequis

- Windows Server 2016 / 2019 / 2022 / 2025, ou Windows 10/11 Pro/Enterprise avec Hyper-V et les outils de gestion Hyper-V.
- .NET Framework 4.5 ou plus récent (déjà inclus dans Windows).
- Droits Administrateur (le programme les demande lui-même).
- Pour USB/IP uniquement : usbipd-win sur l’hôte (le programme peut l’installer) et un client USB/IP dans la VM.

## Installation

1. Décompressez et lancez `HVUsbManager.exe`.
2. La première fois, Windows peut le bloquer : clic droit → Propriétés → **Débloquer**, ou SmartScreen → *Informations complémentaires* → *Exécuter quand même*.
3. Quand vous activez une option de démarrage, le programme propose de se copier dans `C:\Program Files\HVUsbManager\` — répondez **Oui** (recommandé pour la sécurité).

## Disques USB (passthrough)

1. Ouvrez **Disques USB** et sélectionnez le disque.
2. Choisissez la VM et cliquez sur **Connecter à la VM**.
3. Pour le rendre à l’hôte, cliquez sur **Déconnecter de la VM**. Éjectez-le d’abord dans la VM.

Déconnectez toujours depuis le programme — si vous le retirez dans le Gestionnaire Hyper-V, il sera reconnecté automatiquement. Un disque débranché apparaît comme **Absent** ; un disque branché mais pas dans sa VM apparaît comme **En attente**, avec un bouton **Reconnecter**.

## Autres périphériques USB (USB/IP)

1. Ouvrez **Périphériques USB/IP**. Si usbipd-win manque, cliquez sur **Installer usbipd-win**.
2. Sélectionnez le périphérique et cliquez sur **Share**. (**Force** seulement pour les périphériques tenus par l’hôte, ex. claviers.)
3. Sous **Connexion depuis la VM**, choisissez la VM et l’invité Windows ou Linux, puis **Copier les commandes** et exécutez-les dans la VM.
4. **Pare-feu pour cette VM seulement** ouvre TCP 3240 uniquement pour l’IP de cette VM.

**Connexion automatique :** sélectionnez le périphérique et la VM, puis cliquez sur **Connexion automatique à [VM]**. Pour une VM Windows, les identifiants administrateur de la VM sont demandés (non enregistrés), usbip-win2 est installé dans la VM s’il manque (via PowerShell Direct), le périphérique est connecté et se reconnectera à chaque démarrage. Pour une VM Linux, une fenêtre SSH s’ouvre et fait de même.

Le partage survit au redémarrage de l’hôte. Le BusId est le port USB physique — si vous changez de port, partagez à nouveau.

## Paramètres

- **Langue** — automatique ou l’une des 12 langues ; **Exporter un modèle de traduction** pour une nouvelle.
- **Démarrer avec Windows** — s’ouvre masqué dans la zone de notification à la connexion, sans invite UAC.
- **Fermer dans la zone de notification** — le X masque la fenêtre ; quitter depuis l’icône.
- **Restaurer après un redémarrage ou une coupure de courant** — tâche en SYSTEM 1 minute après le démarrage, même sans connexion.
- **Reconnecter automatiquement** — quand un disque enregistré est rebranché.
- **Démarrer les VM restées arrêtées** — après la restauration, démarre les VM avec action de démarrage automatique qui n’ont pas démarré faute de disque.

## Fichiers et ligne de commande

| | |
|---|---|
| Paramètres et affectations enregistrées | `C:\ProgramData\HVUsbManager\config.json` |
| Journal de restauration au démarrage | `C:\ProgramData\HVUsbManager\restore.log` |
| Langues supplémentaires | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Tâches planifiées | Planificateur de tâches → `HVUsbManager` |

- `HVUsbManager.exe --restore` — restaurer les affectations sans fenêtre.
- `HVUsbManager.exe --tray` — démarrer masqué dans la zone de notification.
- `HVUsbManager.exe --lang=fr` — ouvrir dans une langue précise.
- `HVUsbManager.exe --demo` — essayer l’interface avec des données d’exemple ; rien n’est modifié.

## Bon à savoir

- L’hôte et la VM ne peuvent pas utiliser un disque passthrough en même temps.
- Home Assistant OS n’a pas de client USB/IP ; pour Zigbee/Z-Wave, un coordinateur réseau est généralement plus fiable.
- En cas de problème après un redémarrage, consultez d’abord `restore.log`.
- Les clés USB simples sont généralement des *supports amovibles*, et Windows n’autorise pas le passthrough pour elles. Le programme les marque comme **Amovible** et vous oriente vers USB/IP. Les disques durs et SSD USB externes fonctionnent normalement en passthrough.

## Soutien ☕

HV USB Manager est gratuit. S’il vous a fait gagner du temps, vous pouvez [m’offrir un café](https://ko-fi.com/nikolaosmakrygennis). Bugs et idées : [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Utilisation gratuite, y compris au travail — mais sa vente est interdite. Voir [LICENSE](LICENSE).
