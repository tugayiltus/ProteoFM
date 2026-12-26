import js from '@eslint/js';
import importPlugin from 'eslint-plugin-import';
import jsxA11y from 'eslint-plugin-jsx-a11y';
import react from 'eslint-plugin-react';
import reactHooks from 'eslint-plugin-react-hooks';
import reactRefresh from 'eslint-plugin-react-refresh';
import globals from 'globals';
import tseslint from 'typescript-eslint';

/** Properties of components that people read. */
const readProps = '/^(label|title|description|placeholder|alt|intro|hint|aria-label|aria-description|headerTitle|emptyText)$/';
const fixedText = [
  `JSXAttribute[name.name=${readProps}] > Literal[value=/\\p{L}/u]`,
  `JSXAttribute[name.name=${readProps}] > JSXExpressionContainer > Literal[value=/\\p{L}/u]`,
  `JSXAttribute[name.name=${readProps}] > JSXExpressionContainer > ConditionalExpression > Literal[value=/\\p{L}/u]`,
  ':matches(JSXElement, JSXFragment) > JSXExpressionContainer > Literal[value=/\\p{L}/u]',
  ':matches(JSXElement, JSXFragment) > JSXExpressionContainer > ConditionalExpression > Literal[value=/\\p{L}/u]',
  ':matches(JSXElement, JSXFragment) > JSXText[value=/\\p{L}/u]',
].map((selector) => ({ selector, message: 'Texts that people read belong into src/i18n/locales.' }));

const generated = ['src/api/schema.d.ts', 'src/astryx-themes.js'];

export default tseslint.config(
  { ignores: ['dist*/', 'coverage/', 'node_modules/', 'test-results/', 'playwright-report/', ...generated] },
  js.configs.recommended,
  {
    files: ['**/*.{ts,tsx}'],
    extends: [
      ...tseslint.configs.recommendedTypeChecked,
      react.configs.flat.recommended,
      react.configs.flat['jsx-runtime'],
      reactHooks.configs.flat.recommended,
      jsxA11y.flatConfigs.recommended,
    ],
    plugins: { import: importPlugin },
    languageOptions: {
      globals: globals.browser,
      parserOptions: { projectService: true, tsconfigRootDir: import.meta.dirname },
    },
    settings: { react: { version: 'detect' } },
    rules: {
      '@typescript-eslint/no-explicit-any': 'error',
      // Taking a property out of an object is how it is left out of the rest.
      '@typescript-eslint/no-unused-vars': ['error', { ignoreRestSiblings: true }],
      '@typescript-eslint/no-floating-promises': 'error',
      '@typescript-eslint/no-misused-promises': 'error',
      '@typescript-eslint/no-non-null-assertion': 'error',
      '@typescript-eslint/naming-convention': [
        'error',
        { selector: 'typeLike', format: ['PascalCase'] },
        { selector: 'function', format: ['camelCase', 'PascalCase'] },
        // The underscore marks a property that is only taken out of an object.
        { selector: 'variable', format: ['camelCase', 'PascalCase', 'UPPER_CASE'], leadingUnderscore: 'allow' },
        { selector: 'parameter', format: ['camelCase', 'PascalCase'], leadingUnderscore: 'allow' },
      ],
      'import/no-duplicates': 'error',
      'import/order': ['error', { alphabetize: { order: 'asc' }, 'newlines-between': 'never' }],
      'react/no-unstable-nested-components': 'error',
      'react/jsx-no-constructed-context-values': 'error',
      'react/no-object-type-as-default-prop': 'error',
    },
  },
  // The trial pages are not published and have no translations.
  { files: ['src/**/*.tsx'], ignores: ['**/*.test.tsx', 'src/trial/**'], rules: { 'no-restricted-syntax': ['error', ...fixedText] } },
  { files: ['src/**/*.tsx'], extends: [reactRefresh.configs.vite] },
);
