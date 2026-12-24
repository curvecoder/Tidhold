# Ajouter ou corriger une langue

L'interface de Tidhold est traduite avec un fichier par langue, dans `web/src/locales/`. L'anglais (`en.json`) sert de
référence : tous les autres fichiers contiennent les mêmes clés.

## Choisir la langue affichée

Chacun choisit sa langue dans la partie **Langue** de la page **Votre compte**. Le choix **Langue du navigateur** suit
les langues préférées du navigateur. Si aucune d'elles n'a de fichier, l'interface s'affiche en anglais.

## Ajouter une langue

1. Copiez `web/src/locales/en.json` dans un fichier nommé d'après l'étiquette de la langue : `de.json` pour l'allemand,
   `pt-BR.json` pour le portugais du Brésil. Une étiquette commence par un code de langue de deux ou trois lettres
   minuscules. Elle peut se poursuivre par une écriture, comme `Hant`, et par une région, comme `BR` ou `419`.
2. Dans `language.name`, écrivez le nom de la langue dans cette langue même (`Deutsch`, `Português`).
3. Traduisez toutes les valeurs. Laissez tels quels les paramètres entre accolades, comme `{count}` ou `{name}`.
4. Les clés qui se terminent par `.one` et `.other` sont le singulier et le pluriel d'un même texte. Si votre langue a
   davantage de formes de pluriel, utilisez `.other` pour les formes supplémentaires.
5. Dans `web/`, lancez `npx vitest run src/lib/i18n.test.ts`. Ce test échoue si une clé manque, si elle est vide ou si
   ses paramètres diffèrent de ceux de l'anglais. Lancez ensuite `npm run build`.

La nouvelle langue apparaît dans la liste sans autre modification.

## Limites

Les messages écrits par le serveur, par exemple le refus d'un mot de passe, restent en anglais dans toutes les langues.
