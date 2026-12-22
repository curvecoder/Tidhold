# Votre compte

[← Discussion](13-chat.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Téléphone et application installable →](15-phone-app.fr.md)

![La page du compte avec ses repères numérotés](../images/screens/account-annotated.fr.png)

Ouvrez la page avec votre nom en haut à droite de l'écran.

| Repère | Élément | Rôle |
|---|---|---|
| <kbd>1</kbd> | **Langue** | La langue de l'interface sur tous vos appareils. **Langue du navigateur** suit le navigateur. |
| <kbd>2</kbd> | **Stockage** | L'espace que vous utilisez, corbeille comprise, et votre limite si vous en avez une. |
| <kbd>3</kbd> | **Notifications** | Recevoir un résumé de votre [activité](12-activity.fr.md) par e-mail ou avec l'application ntfy. |
| <kbd>4</kbd> | **Présence dans la discussion** | Cache à tout le monde si vous êtes en ligne. Voir [Présence](#présence). |
| <kbd>5</kbd> | **Mot de passe** | Change votre mot de passe. Vos autres appareils sont déconnectés. |
| <kbd>6</kbd> | **Se déconnecter partout** | Termine toutes les sessions, y compris celle-ci. |
| <kbd>7</kbd> | **Clés d'accès** | Ajoute ou retire une passkey. |
| <kbd>8</kbd> | **Application d'authentification** | Active un code venant d'une application de votre téléphone après votre mot de passe. |
| <kbd>9</kbd> | **Mots de passe d'application** | Crée un mot de passe pour une application WebDAV sur un ordinateur ou un téléphone. |
| <kbd>10</kbd> | **Jetons d'API** | Crée un jeton pour un script ou un programme comme Home Assistant. Voir [Jetons d'API](#jetons-dapi). |

## Protéger votre compte

Un second facteur protège vos fichiers si quelqu'un apprend votre mot de passe. Les administrateurs en ont besoin pour
ouvrir l'administration.

- Une **passkey** vous connecte avec votre empreinte, votre visage ou le code PIN de l'appareil, et compte pour deux
  facteurs. Donnez-lui un nom, tel que `Téléphone`, tapez votre mot de passe actuel et sélectionnez
  **Ajouter une clé d'accès**.
- Une **application d'authentification** demande un code venant de votre téléphone après votre mot de passe.
  Sélectionnez **Configurer une application d'authentification**, ajoutez la clé dans l'application, puis tapez le code
  qu'elle affiche. Gardez en lieu sûr les 10 codes de récupération affichés à ce moment : chacun vous connecte une fois
  si vous perdez votre téléphone. Ils ne sont affichés qu'une fois.

## Notifications

Tapez une adresse e-mail ou un sujet ntfy, puis sélectionnez **Enregistrer**. Une adresse e-mail reçoit d'abord un code.
Tapez-le pour confirmer l'adresse. Tant que ce n'est pas fait, rien d'autre n'y est envoyé. Quiconque connaît un sujet
ntfy peut lire vos résumés, donc utilisez un sujet difficile à deviner, ou sélectionnez **Générer**. Laissez un champ
vide pour arrêter. Quand le serveur ne peut pas envoyer d'e-mails ou de messages ntfy, la section l'indique.

## Présence

Dans la [discussion](13-chat.fr.md), les personnes qui peuvent vous écrire voient si vous êtes en ligne, absent ou hors
ligne. Cochez **Masquer ma présence** pour n'afficher aucun état, à personne. Le choix est enregistré aussitôt, et vous
voyez toujours la présence des autres. Cette section n'apparaît que si la discussion est activée.

## Mots de passe d'application

WebDAV permet à un ordinateur ou à une application de téléphone d'ouvrir vos fichiers comme un lecteur réseau, ou de
sauvegarder des photos seule. La section affiche l'adresse et le nom d'utilisateur à donner à l'application. Créez un
mot de passe d'application par appareil, donnez-lui un nom, et copiez-le tout de suite : il n'est plus affiché ensuite.
Un mot de passe d'application n'ouvre que vos fichiers, jamais votre compte. **Révoquer** coupe l'accès de l'appareil.
[Sauvegarder les photos d'un téléphone](../guides/photo-backup.fr.md) en donne un exemple détaillé.

## Jetons d'API

Un jeton d'API permet à un script ou à un programme d'utiliser Tidhold en votre nom. Il n'a que les droits que vous
cochez, et cesse de fonctionner à la date choisie. Sélectionnez **Créer un jeton d'API**, donnez-lui un nom, cochez ses
droits et choisissez sa durée en jours. S'il tourne toujours depuis chez vous, ajoutez les réseaux d'où il peut venir.
Tapez votre mot de passe pour confirmer. Le jeton ne s'affiche qu'une fois : copiez-le tout de suite. La liste montre
les droits, les réseaux, la date de fin et la dernière utilisation de chaque jeton. **Révoquer** l'arrête aussitôt.
La page [API](../api.fr.md) détaille les droits et donne des exemples.

## Application installable

Sur un téléphone, une tablette ou un ordinateur dont le navigateur le permet, la section **Application sur cet
appareil** installe Tidhold sur l'écran d'accueil, dans sa propre fenêtre. Voir
[Téléphone et application installable](15-phone-app.fr.md).

---

[← Discussion](13-chat.fr.md) · [Guide utilisateur](../user-guide.fr.md) · [Téléphone et application installable →](15-phone-app.fr.md)
