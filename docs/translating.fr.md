# Ajouter ou corriger une langue

L'interface de Tidhold est traduite à l'aide d'un fichier par langue, dans `web/src/locales/`. L'anglais (`en.json`)
sert de référence : tous les autres fichiers contiennent les mêmes clés.

## Choisir la langue affichée

Chacun choisit sa langue dans la partie **Langue** de la page **Votre compte**. **Langue du navigateur** reprend les
langues préférées du navigateur. Si aucune d'elles n'a de fichier, l'interface s'affiche en anglais.

## Ajouter une langue

1. Copiez `web/src/locales/en.json` dans un fichier qui porte l'étiquette de la langue : `de.json` pour l'allemand,
   `pt-BR.json` pour le portugais du Brésil. Une étiquette se compose d'un code de langue de deux ou trois lettres en
   minuscules, suivi le cas échéant d'une écriture, comme `Hant`, et d'une région, comme `BR` ou `419`.
2. Dans `language.name`, indiquez le nom de la langue dans cette langue même (`Deutsch`, `Português`).
3. Traduisez toutes les valeurs. Laissez tels quels les paramètres entre accolades, comme `{count}` ou `{name}`.
4. Les clés qui se terminent par `.one` et `.other` sont le singulier et le pluriel d'un même texte. Les langues qui ont
   davantage de formes de pluriel utilisent `.other` pour les formes supplémentaires.
5. Dans `web/`, exécutez `npx vitest run src/lib/i18n.test.ts`. Ce test échoue si une clé manque, si elle est vide ou si
   ses paramètres diffèrent de ceux de l'anglais. Exécutez ensuite `npm run build`.

La nouvelle langue apparaît alors dans la liste, sans aucune autre modification.

## Limites

Les messages produits par le serveur, par exemple le refus d'un mot de passe, restent en anglais quelle que soit la
langue choisie.
