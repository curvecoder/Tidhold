# Ajouter ou corriger une langue

L'interface de Tidhold est traduite avec un fichier par langue dans `web/src/locales/`. L'anglais (`en.json`) sert de
référence : tous les autres fichiers ont les mêmes clés.

## Choisir la langue affichée

Chaque personne choisit dans **Compte > Langue**. **Langue du navigateur** suit les langues préférées du navigateur et
revient à l'anglais quand aucune n'a de fichier.

## Ajouter une langue

1. Copiez `web/src/locales/en.json` dans un fichier nommé d'après l'étiquette de la langue : `de.json` pour l'allemand,
   `pt-BR.json` pour le portugais du Brésil. Une étiquette est une langue en minuscules de deux ou trois lettres,
   éventuellement suivie d'une écriture comme `Hant` et d'une région comme `BR` ou `419`.
2. Mettez dans `language.name` le nom de la langue dans cette langue (`Deutsch`, `Português`).
3. Traduisez chaque valeur. Gardez tels quels les emplacements entre accolades, comme `{count}` ou `{name}`.
4. Les clés finissant par `.one` et `.other` sont le singulier et le pluriel d'un même texte. Les langues qui ont plus
   de formes de pluriel utilisent `.other` pour celles-ci.
5. Dans `web/`, lancez `npx vitest run src/lib/i18n.test.ts` : il échoue si une clé manque, est vide ou n'a pas les
   mêmes emplacements. Lancez ensuite `npm run build`.

La nouvelle langue apparaît dans la liste sans autre changement.

## Limites

Les messages écrits par le serveur, comme un mot de passe refusé, sont en anglais dans toutes les langues.
