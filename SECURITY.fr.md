# Politique de sécurité

[English version](SECURITY.md)

## Versions prises en charge

Seule la dernière version reçoit des correctifs de sécurité. Pour mettre à jour, lancez `sh get-tidhold.sh` : le
script vérifie d'abord la signature de la version.

## Signaler une vulnérabilité

N'ouvrez pas de ticket public. Dans l'onglet **Security** du dépôt, cliquez sur **Report a vulnerability** : votre
signalement reste privé, entre vous et le mainteneur.

Indiquez si possible :

- la version (donnée par `tidholdctl status` ou par le nom de l'archive) ;
- ce qu'un attaquant peut faire, et ce qu'il lui faut au départ (un compte, un lien public, un accès au réseau local) ;
- les étapes ou une requête qui reproduisent le problème.

Tidhold est maintenu par une seule personne, sur son temps libre. Chaque signalement est lu dans la semaine. Le
correctif est livré dans une nouvelle version, publiée avec un avis de sécurité qui vous cite, sauf si vous préférez
ne pas l'être.

## Périmètre

Sont concernés : le serveur, l'interface, `tidholdctl`, `get-tidhold.sh`, les archives des versions et leur
signature.

Ne sont pas concernés : le reverse proxy, le système d'exploitation et LibreOffice eux-mêmes, ni les attaques qui
supposent déjà les droits root sur le serveur. En revanche, la façon dont Tidhold les met en œuvre, y compris les
fichiers qu'il fournit pour eux, fait partie du périmètre.

## Comment Tidhold est testé

En plus des tests unitaires, d'intégration et dans le navigateur, chaque version passe la suite automatisée de tests de
sécurité (OWASP ZAP, Nuclei, testssl.sh) décrite dans [Lancer les tests de sécurité](docs/operations/security-tests.fr.md).
