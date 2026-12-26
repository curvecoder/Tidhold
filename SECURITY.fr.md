# Politique de sécurité

[English version](SECURITY.md)

## Versions prises en charge

Les correctifs de sécurité ne sont publiés que pour la dernière version. Mettez donc votre serveur à jour avec
`sh get-tidhold.sh`, qui vérifie la signature de la version avant de l'installer.

## Signaler une vulnérabilité

N'ouvrez pas de ticket public. Dans l'onglet **Security** du dépôt, cliquez sur **Report a vulnerability** : seul le
mainteneur lira votre message.

Précisez si possible :

- votre version de Tidhold, que donnent `tidholdctl status` et le nom de l'archive ;
- ce qu'un attaquant peut faire, et ce qu'il doit déjà avoir pour y arriver (un compte, un lien public, un accès au
  réseau local) ;
- les étapes à suivre, ou une requête qui montre la faille.

Une seule personne maintient Tidhold, sur son temps libre. Elle lit chaque signalement dans la semaine. La correction
sort dans une nouvelle version, et l'avis de sécurité paraît en même temps. Votre nom y figure, sauf si vous préférez
rester anonyme.

## Périmètre

Vous pouvez signaler une faille dans le serveur, l'interface, `tidholdctl`, `get-tidhold.sh`, les archives des versions
ou leur signature.

Le reverse proxy, le système d'exploitation et LibreOffice ne dépendent pas de Tidhold : signalez leurs failles à leurs
auteurs. En revanche, la façon dont Tidhold s'en sert nous concerne, y compris les fichiers qu'il fournit pour eux. Une
attaque qui suppose d'être déjà root sur le serveur n'est pas prise en compte.

## Comment Tidhold est testé

Chaque version passe des tests unitaires, des tests d'intégration et des tests dans le navigateur. Des outils de
sécurité (OWASP ZAP, Nuclei, Schemathesis et un fuzzer WebDAV) l'attaquent aussi. La page
[Lancer les tests de sécurité](docs/operations/security-tests.fr.md) explique comment, et
[Résultats des tests de sécurité](docs/operations/security-results.fr.md) dit ce qu'ils ont trouvé.
