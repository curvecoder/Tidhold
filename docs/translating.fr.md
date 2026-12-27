# Ajouter ou corriger une langue

[Documentation](README.fr.md) · [English version](translating.md)

Chaque langue de l'interface tient dans un fichier de `web/src/locales/`. L'anglais (`en.json`) sert de référence : les
autres fichiers contiennent les mêmes clés.

## Choisir la langue affichée

Chaque utilisateur choisit sa langue dans **Votre compte**, à la partie **Langue**. Avec **Langue du navigateur**,
Tidhold suit les préférences du navigateur, et s'affiche en anglais s'il ne connaît aucune des langues demandées.

## Ajouter une langue

1. Copiez `web/src/locales/en.json` et donnez à la copie le nom de la langue : `de.json` pour l'allemand, `pt-BR.json`
   pour le portugais du Brésil. Ce nom commence par un code de deux ou trois lettres minuscules. Vous pouvez y ajouter
   une écriture, comme `Hant`, et une région, comme `BR` ou `419`.
2. Dans `language.name`, écrivez le nom de la langue tel que le disent ceux qui la parlent (`Deutsch`, `Português`).
3. Traduisez toutes les valeurs, sans toucher aux paramètres entre accolades, comme `{count}` ou `{name}`.
4. Un texte qui dépend d'un nombre a deux clés : `.one` pour le singulier et `.other` pour le pluriel. Si votre langue a
   plusieurs pluriels, `.other` sert pour tous.
5. Dans `web/`, lancez `npx vitest run src/lib/i18n.test.ts`. Le test échoue s'il manque une clé, si une valeur est vide
   ou si ses paramètres ne sont pas ceux de l'anglais. Lancez ensuite `npm run build`.

La langue apparaît alors dans la liste. Il n'y a rien d'autre à modifier.

## Limites

Le journal du serveur et les messages de `tidholdctl` restent en anglais, quelle que soit la langue choisie.
