# Politique de sécurité

[English version](SECURITY.md)

## Versions prises en charge

Seule la dernière version reçoit des correctifs de sécurité. Pour mettre à jour, lancez `sh get-tidhold.sh`. Le script
vérifie d'abord la signature de la version.

## Signaler une vulnérabilité

N'ouvrez pas de ticket public. Dans l'onglet **Security** du dépôt, cliquez sur **Report a vulnerability**. Votre
signalement reste alors privé, entre vous et le mainteneur.

Indiquez si possible :

- la version, donnée par `tidholdctl status` ou par le nom de l'archive ;
- ce qu'un attaquant peut faire, et ce qu'il lui faut au départ (un compte, un lien public, un accès au réseau local) ;
- les étapes ou une requête qui le montrent.

Tidhold est maintenu par une seule personne, sur son temps libre. Chaque signalement est lu dans la semaine. Le
correctif arrive dans une nouvelle version, et l'avis de sécurité est publié en même temps. Il vous cite, sauf si vous
préférez ne pas apparaître.

## Périmètre

Dans le périmètre : le serveur, l'interface, `tidholdctl`, `get-tidhold.sh`, les archives des versions et leur
signature.

Hors périmètre : le reverse proxy, le système d'exploitation et LibreOffice eux-mêmes, ainsi que les attaques qui
supposent déjà les droits root sur le serveur. En revanche, la façon dont Tidhold les fait fonctionner, y compris les
fichiers qu'il fournit pour eux, reste dans le périmètre.

## Comment Tidhold est testé

En plus des tests unitaires, des tests d'intégration et des tests dans le navigateur, chaque version passe la suite de
tests de sécurité automatisés (OWASP ZAP, Nuclei, testssl.sh). Elle est décrite dans
[Lancer les tests de sécurité](docs/operations/security-tests.fr.md).
