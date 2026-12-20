# Politique de sécurité

[English version](SECURITY.md)

## Versions prises en charge

Seule la dernière version reçoit les correctifs de sécurité. Mettez à jour avec `sh get-tidhold.sh`, qui vérifie d'abord la signature de la version.

## Signaler une vulnérabilité

N'ouvrez pas de ticket public. Utilisez **Report a vulnerability** dans l'onglet **Security** du dépôt : le signalement reste privé entre vous et le mainteneur.

Merci d'indiquer :

- la version (`tidholdctl status` ou le nom de l'archive) ;
- ce qu'un attaquant peut faire, et ce dont il a besoin au préalable (un compte, un lien public, un accès au réseau local) ;
- les étapes ou une requête qui le montrent.

Tidhold est maintenu par une seule personne, sur son temps libre. Les signalements sont lus dans la semaine ; le correctif arrive dans une nouvelle version, et l'avis de sécurité est publié avec elle, en vous citant sauf si vous préférez le contraire.

## Périmètre

Dans le périmètre : le serveur, l'interface, `tidholdctl`, `get-tidhold.sh`, les archives et leur signature.

Hors périmètre : le reverse proxy, le système d'exploitation et LibreOffice eux-mêmes, et les attaques qui demandent déjà les droits root sur le serveur. La façon dont Tidhold les lance, y compris les fichiers qu'il fournit pour eux, reste dans le périmètre.

## Comment Tidhold est testé

Chaque version passe la suite de tests de sécurité automatisée (OWASP ZAP, Nuclei, testssl.sh) décrite dans [Lancer les tests de sécurité](docs/operations/security-tests.fr.md), en plus des tests unitaires, d'intégration et dans le navigateur.
