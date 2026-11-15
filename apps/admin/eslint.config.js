import js from '@eslint/js'
import globals from 'globals'
import jsxA11y from 'eslint-plugin-jsx-a11y'
import reactHooks from 'eslint-plugin-react-hooks'
import reactRefresh from 'eslint-plugin-react-refresh'
import tseslint from 'typescript-eslint'
import { defineConfig, globalIgnores } from 'eslint/config'

// UI-002: HTTP only through src/api; SEC-UI-002: no raw HTML injection.
const baseRestrictions = [
  { selector: "CallExpression[callee.name='fetch']", message: 'Use the generated API client in src/api; no direct fetch (UI-002).' },
  { selector: "CallExpression[callee.object.name='window'][callee.property.name='fetch']", message: 'Use the generated API client in src/api; no direct fetch (UI-002).' },
  { selector: "JSXAttribute[name.name='dangerouslySetInnerHTML']", message: 'Server text is rendered as text (SEC-UI-002).' },
]
// UI-001 / UI-T-002: design tokens only. Colour or pixel literals in class names are errors (shadcn copies in src/shared/ui are exempt).
const styleRestrictions = [
  { selector: String.raw`JSXAttribute[name.name='className'] Literal[value=/#[0-9a-fA-F]{3,8}\b/]`, message: 'Hard-coded colour: use a design token (bg-primary, text-muted-foreground ...).' },
  { selector: String.raw`Literal[value=/\[#[0-9a-fA-F]{3,8}\]/]`, message: 'Hard-coded colour: use a design token.' },
  { selector: "Literal[value=/-\[-?[0-9.]+px\]/]", message: 'Pixel literal: use the spacing, radius or type tokens.' },
]

export default defineConfig([
  globalIgnores(['dist', 'coverage', 'playwright-report', 'test-results']),
  {
    files: ['**/*.{ts,tsx}'],
    extends: [
      js.configs.recommended,
      tseslint.configs.recommended,
      reactHooks.configs.flat.recommended,
      reactRefresh.configs.vite,
      jsxA11y.flatConfigs.recommended,
    ],
    languageOptions: {
      ecmaVersion: 2020,
      globals: globals.browser,
    },
  },
  {
    files: ['src/**/*.{ts,tsx}'],
    ignores: ['src/api/**', 'src/**/*.test.{ts,tsx}'],
    rules: { 'no-restricted-syntax': ['error', ...baseRestrictions] },
  },
  {
    files: ['src/**/*.{ts,tsx}'],
    ignores: ['src/api/**', 'src/shared/ui/**', 'src/**/*.test.{ts,tsx}'],
    rules: { 'no-restricted-syntax': ['error', ...baseRestrictions, ...styleRestrictions] },
  },
  {
    // shadcn copies and helpers export non-components next to components by design.
    files: ['src/shared/ui/**'],
    rules: { 'react-refresh/only-export-components': 'off' },
  },
])
