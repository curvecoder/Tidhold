# Votre compte

[← Discussion](13-chat.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Téléphone et application installable →](15-phone-app.fr.md)

![La page du compte avec ses repères numérotés](../images/screens/account-annotated.fr.png)

Pour ouvrir cette page, cliquez sur vos initiales, en haut à droite de l'écran, puis sur **Mon compte**.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Langue** | La langue de l'interface, sur tous vos appareils. **Langue du navigateur** reprend celle du navigateur. |
| <kbd>2</kbd> | **Stockage** | L'espace que vous occupez, corbeille comprise, et votre limite si vous en avez une. |
| <kbd>3</kbd> | **Notifications** | Vous permet de recevoir un résumé de votre [activité](12-activity.fr.md) par e-mail ou dans l'application ntfy. |
| <kbd>4</kbd> | **Présence dans la discussion** | Empêche tout le monde de voir si vous êtes en ligne. Voir [Présence](#présence). |
| <kbd>5</kbd> | **Mot de passe** | Change votre mot de passe. Vos autres appareils sont déconnectés, et vos mots de passe d'application et jetons d'API supprimés. |
| <kbd>6</kbd> | **Se déconnecter partout** | Ferme toutes vos sessions, y compris celle-ci, et supprime vos mots de passe d'application et jetons d'API. |
| <kbd>7</kbd> | **Clés d'accès** | Ajoute ou supprime une clé d'accès. |
| <kbd>8</kbd> | **Application d'authentification** | Demande, après le mot de passe, un code affiché par une application de votre téléphone. |
| <kbd>9</kbd> | **Mots de passe d'application** | Crée un mot de passe pour une application WebDAV, sur un ordinateur ou un téléphone. |
| <kbd>10</kbd> | **Jetons d'API** | Crée un jeton pour un script ou un programme, par exemple Home Assistant. Voir [Jetons d'API](#jetons-dapi). |

## Protéger votre compte

Si quelqu'un découvre votre mot de passe, un second facteur protège encore vos fichiers. Les administrateurs doivent en
avoir un pour accéder à l'administration.

- Une **clé d'accès** vous connecte avec votre empreinte, votre visage ou le code de l'appareil. Elle compte à elle
  seule pour deux facteurs. Donnez-lui un nom, par exemple `Téléphone`, saisissez votre mot de passe actuel, puis
  cliquez sur **Ajouter une clé d'accès**.
- Une **application d'authentification** vous demande, après votre mot de passe, un code affiché sur votre téléphone.
  Cliquez sur **Configurer une application d'authentification**, ajoutez la clé dans l'application, puis saisissez le
  code qu'elle affiche. Tidhold vous donne alors 10 codes de récupération. Conservez-les en lieu sûr : si vous perdez
  votre téléphone, chacun vous permet de vous connecter une fois. Ils ne s'affichent qu'à ce moment-là.

## Notifications

Saisissez une adresse e-mail ou un sujet ntfy, puis cliquez sur **Enregistrer**. Une adresse e-mail reçoit d'abord un
code. Saisissez-le pour confirmer l'adresse. Tant qu'elle n'est pas confirmée, rien d'autre ne lui est envoyé.

Toute personne qui connaît un sujet ntfy peut lire vos résumés. Choisissez donc un sujet difficile à deviner, ou
cliquez sur **Générer**. Pour ne plus rien recevoir, videz le champ. Si le serveur ne peut pas envoyer d'e-mails ou de
messages ntfy, cette partie vous le signale.

## Présence

Dans la [discussion](13-chat.fr.md), les personnes qui peuvent vous écrire voient si vous êtes en ligne, absent ou hors
ligne. Cochez **Masquer ma présence** pour que plus personne ne voie votre état. Ce choix est enregistré immédiatement,
et vous continuez de voir la présence des autres. Cette partie n'apparaît que si la discussion est activée.

## Mots de passe d'application

WebDAV permet à un ordinateur ou à une application de téléphone d'ouvrir vos fichiers comme un lecteur réseau, ou de
sauvegarder vos photos automatiquement. Cette partie affiche l'adresse et le nom d'utilisateur à indiquer à
l'application.

Créez un mot de passe d'application par appareil et donnez-lui un nom. Copiez-le aussitôt : il ne s'affichera plus. Un
mot de passe d'application donne accès à vos fichiers uniquement, jamais à votre compte. **Révoquer** coupe l'accès de
l'appareil. Pour un exemple complet, voir [Sauvegarder les photos d'un téléphone](../guides/photo-backup.fr.md).

La partie **Dossier ou fichier (facultatif)** limite le mot de passe à un seul de vos dossiers, par exemple `KeePass`.
Cliquez sur **Choisir un dossier ou un fichier** et désignez-le dans la liste. Si vous choisissez un fichier, le mot de
passe ouvre le dossier qui le contient. L'adresse du fichier s'affiche alors avec le nouveau mot de passe, prête à être
donnée à l'application. L'appareil
voit alors ce dossier comme la racine de l'adresse WebDAV, et rien d'autre : ni vos autres fichiers, ni les dossiers
partagés avec vous. La liste indique le dossier ouvert par chaque mot de passe. Si vous renommez ou déplacez ce
dossier, le mot de passe le suit. Si vous le supprimez, ou le remplacez par un autre dossier, le mot de passe n'ouvre
plus rien, et la liste vous le signale. Révoquez-le alors et créez-en un nouveau.

Quand le serveur propose les agendas et contacts, le champ **Ce qu'il ouvre** vous laisse choisir entre
**Mes fichiers** et **Mes agendas et contacts**. Un mot de passe pour les agendas et contacts n'ouvre aucun fichier, et
un mot de passe pour les fichiers n'ouvre aucun agenda.

## Agendas et contacts

Vos agendas et carnets d'adresses ont leur propre écran, **Agendas et contacts**. Vous le trouvez dans la barre
latérale ou dans le menu du compte, quand le serveur propose ces services. Il liste vos agendas et carnets
d'adresses, ceux que d'autres comptes partagent avec vous, et l'adresse à indiquer à vos applications d'agenda et de
contacts.

**Renommer**, **Partager** et **Supprimer** s'appliquent à l'un d'eux. **Importer** le remplit à partir d'un fichier
`.ics` ou `.vcf` exporté d'un autre service, puis indique sous sa ligne le nombre d'éléments ajoutés, remplacés ou
refusés, avec le motif de chaque refus. Un agenda ou un carnet supprimé va dans la [corbeille](06-trash.fr.md), d'où
vous pouvez le restaurer. Le formulaire sous la liste crée un nouvel agenda ou carnet d'adresses. Pour configurer les
applications, voir [Synchroniser agendas et contacts](../guides/calendars-and-contacts.fr.md).

## Jetons d'API

Un jeton d'API permet à un script ou à un programme d'utiliser Tidhold en votre nom. Il ne dispose que des droits que
vous cochez, et seulement jusqu'à la date choisie. Pour en créer un :

1. Cliquez sur **Créer un jeton d'API** et donnez-lui un nom.
2. Cochez ses droits et choisissez sa durée de validité en jours.
3. Si le programme fonctionne toujours depuis chez vous, ajoutez les réseaux d'où il peut se connecter.
4. Saisissez votre mot de passe pour confirmer.

Le jeton ne s'affiche qu'une fois : copiez-le aussitôt. La liste indique, pour chaque jeton, ses droits, ses réseaux,
sa date de fin et sa dernière utilisation. **Révoquer** le désactive immédiatement. La page [API](../api.fr.md) détaille
les droits et donne des exemples.

## Application installable

Si votre navigateur le permet, la partie **Application sur cet appareil** installe Tidhold sur l'écran d'accueil d'un
téléphone, d'une tablette ou d'un ordinateur. Tidhold s'ouvre alors dans sa propre fenêtre. Voir
[Téléphone et application installable](15-phone-app.fr.md).

---

[← Discussion](13-chat.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Téléphone et application installable →](15-phone-app.fr.md)
