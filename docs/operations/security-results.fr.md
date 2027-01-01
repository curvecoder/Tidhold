# Résultats des tests de sécurité

[Documentation](../README.fr.md) · [English version](security-results.md)

Cette page présente ce que les tests de sécurité de Tidhold ont trouvé, et ce qu'ils ne permettent pas d'affirmer. Pour
les relancer vous-même, voir [Lancer les tests de sécurité](security-tests.fr.md).

**Dernière version testée : 0.21.1, le 1er janvier 2027.** Aucune faille connue de gravité moyenne ou plus ne reste
ouverte.

## Le serveur attaqué de l'extérieur

Ces outils attaquent une copie jetable de Tidhold, avec les droits d'un administrateur connecté. Ils ont tous été lancés
sur la version 0.21.1.

| Outil | Ce qu'il fait | Résultat |
|---|---|---|
| OWASP ZAP | Attaque les routes de l'API, l'interface et la page d'un lien public | Rien de moyen ou plus grave |
| Nuclei | Cherche des failles et des erreurs de configuration déjà connues | Rien de moyen ou plus grave |
| Schemathesis | Envoie des requêtes inattendues, valides ou non, à chaque route de l'API | Rien de moyen ou plus grave |
| Fuzzer WebDAV | Envoie des requêtes déformées aux fichiers, aux agendas, aux contacts et aux routes de Tidhold Sync | 37 316 requêtes, aucun défaut |

Avant la 0.13.0, le scan de Nuclei pouvait s'arrêter en chemin sans le signaler, et ses résultats étaient alors
incomplets. Il va maintenant jusqu'au bout, et un rapport vide fait échouer le test.

Les scans de la 0.12.0 avaient trouvé une erreur quand un dossier était partagé pendant son déplacement. Le partage pouvait rester sur
l'ancien nom, et un nouveau dossier de ce nom s'ouvrait alors aux mêmes personnes. La relecture de la correction a révélé
deux défauts voisins. Tous trois demandent deux requêtes du même compte au même instant. Ils existent dans les
versions antérieures et sont **corrigés dans la 0.12.0**.

Schemathesis donne parfois une fausse alerte sur les jetons d'API d'un compte. Une fois tous les jetons révoqués, Tidhold répond
par une liste vide, alors que l'outil attendait une erreur. Sur la 0.19.0, ZAP a pris la liste des anciennes versions d'un fichier pour une injection SQL :
il était tombé sur un fichier qui portait le nom de son attaque, puis sur un nom qu'aucun fichier ne portait. Un test rejoue maintenant
l'attaque avec de tels noms de fichiers. Toutes les alertes écartées figurent, avec leur raison, dans
[`security/accepted-findings.json`](../../security/accepted-findings.json).

La configuration HTTPS d'un vrai serveur, placé derrière Nginx Proxy Manager, a obtenu 96 sur 100 avec testssl.sh. Cette
mesure date du 20 décembre 2026 et de la version 0.2.0. Elle dépend surtout du proxy : testez le vôtre.

## Les données d'un autre utilisateur

Un test appelle chaque route du serveur pour atteindre les fichiers, les partages et les réglages d'un autre compte. Il
essaie depuis un compte ordinaire, avec un jeton d'API, en simple lecteur d'un partage, puis sans être connecté. Cela fait
environ 14 000 requêtes, et **aucune n'a donné accès à ce qu'elle visait**. Ce test est relancé à chaque vérification du
code, et une route ajoutée est testée d'office.

## Les fichiers et les messages piégés

AFL++ fabrique des entrées déformées et garde celles qui atteignent une nouvelle partie du code. Il a travaillé deux
heures sur chacun des 20 points d'entrée de Tidhold : agendas, contacts, en-têtes WebDAV, sauvegardes, archives de mise à
jour, etc. Aucune entrée ne l'a bloqué. Les plantages trouvés sont corrigés :

| Où | Ce qui se passait |
|---|---|
| Requêtes WebDAV et CalDAV | Un en-tête XML invalide provoquait une erreur interne |
| Enregistrement d'un appareil pour les notifications | Une adresse invalide provoquait une erreur interne |
| Archives de mise à jour | Une archive abîmée faisait planter `tidholdctl update` |
| Sauvegardes | Une description incomplète faisait planter la liste des sauvegardes |

Chaque entrée fautive est conservée et rejouée à chaque vérification du code.

## La lecture du code

- **CodeQL** ne signale aucune faille, ni dans le serveur, ni dans Tidhold Sync, ni dans l'interface. Sa seule remarque
  recommande de comparer le XML d'une requête WebDAV à un schéma, ce que le protocole ne permet pas. Jusqu'à la 0.12.0, il
  ne reconnaissait que les deux tiers du code C#. Il suit maintenant une vraie compilation.
- **Semgrep** signale huit points. Ce sont de fausses alertes, expliquées dans
  [`security/accepted-sast.json`](../../security/accepted-sast.json).
- **Les dépendances** sont comparées aux failles publiées à chaque vérification du code.
- **Stryker** modifie volontairement le code pour voir si les tests s'en aperçoivent. Les tests ont détecté les
  107 modifications du contrôle des chemins et les 24 du compteur d'essais des liens protégés par un mot de passe. Deux
  autres, dans la détection des liens symboliques, ne se vérifient que sous Linux.

## Les failles trouvées par relecture

Des relectures cherchent un moyen d'entrer, domaine par domaine. Elles sont faites par des agents d'IA, et chaque
constat est confirmé par un test avant d'être corrigé. Celle du 24 décembre 2026 a relevé treize failles, **toutes
corrigées dans la version 0.11.0**. Les plus importantes :

- Changer de mot de passe ou désactiver un compte ne coupait pas ses mots de passe d'application ni ses jetons d'API.
- **Se déconnecter partout** n'agissait pas tout de suite.
- Un dossier restauré depuis la corbeille pouvait redevenir accessible par un ancien partage.
- Écrire un nom d'utilisateur autrement permettait de contourner en partie le blocage après plusieurs échecs.
- Pendant un retour à la version précédente, un lien symbolique placé par un attaquant pouvait être suivi.

Avant la 0.15.0, six relecteurs qui ne connaissaient pas le projet ont lu tout son code. Ils ont surtout trouvé des pannes
au mauvais moment, comme une mise à jour ou une restauration laissée à moitié faite. Un seul constat touchait aux accès : une
session d'administrateur laissée ouverte suffisait pour nommer un autre administrateur. Tidhold redemande maintenant le mot
de passe. Tous les défauts confirmés sont **corrigés dans la version 0.15.0**, sauf quelques limites gardées volontairement et
listées dans la [note de suivi](../progress.md), en anglais.

Avant la 0.17.0, un relecteur qui ne connaissait pas le projet a cherché tout ce qui pouvait faire perdre des données à
Tidhold Sync. Il a trouvé un défaut sérieux : quand un disque externe ou réseau disparaissait en pleine synchronisation et
perdait ses dernières écritures, une ancienne version d'un fichier pouvait remplacer la plus récente sur le serveur. Ce
défaut est **corrigé dans la version 0.17.0**. Le reste du code n'a pas été relu de cette façon pour cette version.

Avant la 0.18.0, une IA qui ne savait rien du projet a relu tout le code, et un second relecteur a cherché ce qui se passe
quand plusieurs requêtes arrivent au même instant. Voici les défauts qui touchaient aux accès :

- Les sessions d'un compte désactivé pouvaient rester ouvertes un moment, discussions en direct comprises.
- Une connexion en attente du second facteur restait valable jusqu'à cinq minutes après un changement de mot de passe.
- Un lien de dépôt fermé pendant l'arrivée des fichiers les acceptait quand même.
- Tidhold Sync pouvait envoyer des fichiers que l'utilisateur avait exclus, quand un fichier du serveur prenait le nom de
  leur dossier.

Les défauts confirmés, ceux-ci comme ceux liés aux pannes, sont **corrigés dans la version 0.18.0**, sauf quelques limites
gardées volontairement et listées dans la [note de suivi](../progress.md), en anglais.

Pour la 0.19.0, seul ce qui avait changé a été relu. L'essai de la mise à jour avait montré qu'après une restauration arrêtée en
route, le serveur pouvait redémarrer avec des fichiers manquants, que Tidhold Sync aurait crus supprimés. La relecture a trouvé d'autres
façons d'en arriver là, comme un redémarrage de la machine. Toutes sont **fermées dans la version 0.19.0**.

Avant la 0.20.0, une IA qui ne savait rien du projet a relu tout le code. Elle a cherché ce qui se passe quand plusieurs requêtes
arrivent au même instant, ou quand une opération s'arrête en route. Voici les défauts qui touchaient aux accès ou au bon
fonctionnement du serveur :

- Un compte supprimé dont la session était encore ouverte pouvait arrêter le serveur en activant les notifications. Le
  serveur redémarrait ensuite tout seul.
- Pendant un verrouillage d'urgence, un administrateur à qui on retirait son rôle gardait sa session ouverte et ses mots de
  passe d'application.
- En envoyant beaucoup de mots de passe d'un coup à un lien public, on pouvait dépasser la limite d'essais.

Les autres pouvaient rendre des fichiers indisponibles ou abîmer une sauvegarde, par exemple après une restauration arrêtée en
route. Les défauts confirmés sont **corrigés dans la version 0.20.0**, sauf les limites listées dans la
[note de suivi](../progress.md), en anglais. Avec des envois inachevés, un compte pouvait aussi occuper
jusqu'au double de son quota environ. La version 0.21.0 le corrige.

Si vos fichiers sont sur un disque de ce type et que votre version de Tidhold Sync est antérieure à la 0.17.0, mettez-la à jour.
Si vous utilisez une version antérieure à la 0.20.0, [mettez votre serveur à jour](installation.fr.md).

## Ce que ces résultats ne disent pas

- **Aucun audit extérieur n'a eu lieu.** Aucune société ni aucun chercheur indépendant n'a examiné Tidhold.
- **Une absence d'alerte ne prouve pas une absence de faille.** Les outils trouvent ce qu'ils savent chercher.
- **Votre installation compte autant que le logiciel.** Le proxy, le système et les sauvegardes restent à protéger. Voir
  [Durcir un serveur Tidhold](hardening.fr.md).
- **Tidhold Sync n'est couvert qu'en partie.** Les routes qu'il utilise sur le serveur sont testées comme les autres, et
  son code a été lu par les mêmes outils. L'application elle-même est encore à l'essai.

Si vous trouvez une faille, la [politique de sécurité](../../SECURITY.fr.md) explique comment la signaler en privé.
