# Votre compte

[← Discussion](13-chat.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Téléphone et application installable →](15-phone-app.fr.md) · [English version](14-account.md)

![La page du compte avec ses repères numérotés](../images/screens/account-annotated.fr.png)

Cliquez sur vos initiales, en haut à droite de l'écran, puis sur **Mon compte**.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Langue** | La langue de Tidhold, sur tous vos appareils. Avec **Langue du navigateur**, Tidhold prend celle de votre navigateur. |
| <kbd>2</kbd> | **Stockage** | La place que vous occupez, corbeille comprise, et votre limite si vous en avez une. |
| <kbd>3</kbd> | **Notifications** | Vous envoie un résumé de votre [activité](12-activity.fr.md), par e-mail ou dans l'application ntfy. |
| <kbd>4</kbd> | **Présence dans la discussion** | Empêche les autres de voir si vous êtes en ligne. Voir [Présence](#présence). |
| <kbd>5</kbd> | **Mot de passe** | Change votre mot de passe. Vos autres appareils sont alors déconnectés. Vos mots de passe d'application et vos jetons d'API sont supprimés. |
| <kbd>6</kbd> | **Se déconnecter partout** | Déconnecte tous vos appareils, y compris celui que vous utilisez. Vos mots de passe d'application et vos jetons d'API sont supprimés. |
| <kbd>7</kbd> | **Clés d'accès** | Ajoute ou supprime une clé d'accès. |
| <kbd>8</kbd> | **Application d'authentification** | Vous demande, après le mot de passe, un code affiché sur votre téléphone. |
| <kbd>9</kbd> | **Mots de passe d'application** | Crée un mot de passe pour une application WebDAV, sur un ordinateur ou un téléphone. |
| <kbd>10</kbd> | **Jetons d'API** | Crée un jeton pour un script ou un programme, par exemple Home Assistant. Voir [Jetons d'API](#jetons-dapi). |

## Protéger votre compte

Un second facteur protège vos fichiers même si quelqu'un découvre votre mot de passe. Vous avez le choix entre deux.
Pour accéder à l'administration, les administrateurs doivent en avoir un.

- Une **clé d'accès** vous connecte avec votre empreinte, votre visage ou le code de l'appareil. Elle compte à elle
  seule pour deux facteurs. Donnez-lui un nom, par exemple `Téléphone`, saisissez votre mot de passe actuel, puis
  cliquez sur **Ajouter une clé d'accès**.
- Une **application d'authentification** affiche sur votre téléphone un code à saisir après votre mot de passe. Cliquez
  sur **Configurer une application d'authentification**, ajoutez la clé dans l'application, puis saisissez le code
  qu'elle affiche. Tidhold vous donne alors 10 codes de récupération. Notez-les tout de suite, car vous ne les reverrez
  pas, et gardez-les en lieu sûr. Si vous perdez votre téléphone, chaque code vous connecte une fois.

Dès que vous avez un second facteur, Tidhold vous le redemande, avec votre mot de passe, avant tout changement : nouvelle
clé d'accès, suppression, nouveaux codes. Même si quelqu'un trouve votre ordinateur ouvert et connaît votre mot de passe,
il ne peut pas le remplacer. Vous avez perdu votre téléphone ? Cliquez sur **Utiliser plutôt un code de récupération**. Si
vous n'aviez qu'une clé d'accès et que vous l'avez perdue, un administrateur peut réinitialiser vos seconds facteurs.

## Notifications

Saisissez une adresse e-mail ou un sujet ntfy, puis cliquez sur **Enregistrer**. Pour une adresse e-mail, Tidhold envoie
d'abord un code. Saisissez-le pour confirmer que l'adresse est bien la vôtre. D'ici là, elle ne reçoit rien d'autre.

Un sujet ntfy n'est pas secret : toute personne qui le connaît peut lire vos résumés. Choisissez-en un difficile à
deviner, ou cliquez sur **Générer**. Pour ne plus rien recevoir, videz le champ. Si le serveur ne peut pas envoyer
d'e-mails ou de messages ntfy, cette partie vous le signale.

## Présence

Dans la [discussion](13-chat.fr.md), les personnes qui peuvent vous écrire voient si vous êtes en ligne, absent ou hors
ligne. Pour que plus personne ne le voie, cochez **Masquer ma présence**. C'est immédiat, et vous continuez à voir la
présence des autres. Si l'administrateur a désactivé la discussion, cette partie n'apparaît pas.

## Mots de passe d'application

Avec WebDAV, un ordinateur ouvre vos fichiers comme un lecteur réseau, et un téléphone peut sauvegarder ses photos tout
seul. Cette partie affiche l'adresse et le nom d'utilisateur à donner à l'application.

Créez un mot de passe d'application par appareil et donnez-lui un nom. Copiez-le tout de suite : vous ne le reverrez
pas. Il donne accès à vos fichiers, jamais à votre compte. Pour couper l'accès d'un appareil, cliquez sur **Révoquer**.
Le guide [Sauvegarder les photos d'un téléphone](../guides/photo-backup.fr.md) montre un exemple de bout en bout.

Vous pouvez limiter un mot de passe à un seul dossier, par exemple `KeePass`. Sous **Dossier ou fichier (facultatif)**,
cliquez sur **Choisir un dossier ou un fichier** et désignez-le dans la liste. L'appareil ne voit alors que ce dossier,
à la racine de l'adresse WebDAV. Vos autres fichiers et les dossiers partagés avec vous lui restent fermés.

Si vous choisissez un fichier, le mot de passe ouvre le dossier où il se trouve. L'adresse du fichier s'affiche avec le
nouveau mot de passe, prête à être copiée dans l'application.

La liste indique quel dossier ouvre chaque mot de passe. Vous pouvez renommer ou déplacer ce dossier sans rien changer.
En revanche, si vous le supprimez ou le remplacez par un autre, le mot de passe n'ouvre plus rien, et la liste vous le
signale. Révoquez-le et créez-en un nouveau.

Si le serveur propose les agendas et les contacts, choisissez **Mes fichiers** ou **Mes agendas et contacts** dans le
champ **Ce qu'il ouvre**. Un mot de passe ouvre soit vos fichiers, soit vos agendas et vos contacts, jamais les deux.

## Agendas et contacts

Vos agendas et vos carnets d'adresses ont leur propre écran, **Agendas et contacts**. Ouvrez-le depuis la barre latérale
ou le menu du compte. Il n'apparaît que si le serveur propose ce service. Vous y trouvez aussi les agendas et les
carnets que d'autres partagent avec vous, et l'adresse à donner à vos applications.

- **Renommer**, **Partager** et **Supprimer** se trouvent à côté de chaque agenda et de chaque carnet. Ceux que vous
  supprimez vont dans la [corbeille](06-trash.fr.md), où vous pouvez les restaurer.
- **Importer** ajoute le contenu d'un fichier `.ics` ou `.vcf` exporté d'un autre service. Tidhold indique ensuite, sous
  la ligne, combien d'éléments il a ajoutés, remplacés ou refusés, et pourquoi il a refusé chacun.
- Pour créer un agenda ou un carnet d'adresses, utilisez le formulaire sous la liste.

Pour régler vos applications, voir [Synchroniser agendas et contacts](../guides/calendars-and-contacts.fr.md).

## Jetons d'API

Avec un jeton d'API, un script ou un programme utilise Tidhold en votre nom. Il ne peut faire que ce que vous avez
coché, et seulement jusqu'à la date choisie. Pour en créer un :

1. Cliquez sur **Créer un jeton d'API** et donnez-lui un nom.
2. Cochez ses droits et choisissez combien de jours il est valable.
3. Si le programme se connecte toujours depuis chez vous, indiquez les réseaux d'où il peut se connecter.
4. Saisissez votre mot de passe pour confirmer.

Copiez le jeton tout de suite : il ne s'affiche qu'une fois. La liste montre ensuite les droits de chaque jeton, ses
réseaux, sa date de fin et sa dernière utilisation. Cliquez sur **Révoquer** pour le désactiver immédiatement. La page
[API](../api.fr.md) détaille les droits et donne des exemples.

## Application installable

La partie **Application sur cet appareil** ajoute Tidhold à l'écran d'accueil de votre téléphone, de votre tablette ou
de votre ordinateur. Il s'ouvre alors dans sa propre fenêtre. Si vous ne voyez pas cette partie, votre navigateur ne le
permet pas. Voir [Téléphone et application installable](15-phone-app.fr.md).

---

[← Discussion](13-chat.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Téléphone et application installable →](15-phone-app.fr.md)
