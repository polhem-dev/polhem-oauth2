// @ts-check
import { themes as prismThemes } from 'prism-react-renderer';

const repoUrl = 'https://github.com/polhem-dev/polhem-oauth2';

// The order of the documents in llms.txt and llms-full.txt: the index first, the release notes last.
const llmsOrder = [
  'generated/docs/README.md',
  'generated/docs/guides/**',
  'generated/docs/providers/**',
  'generated/docs/changelogs/**',
];

/** @type {import('@docusaurus/types').Config} */
const config = {
  title: 'Polhem.OAuth2',
  tagline: 'Sign in with OAuth2 and OpenID Connect from every kind of .NET application',
  // The address has the same structure as the Polhem documentation website: the repository name, then the page.
  url: 'https://polhem-dev.github.io',
  baseUrl: '/polhem-oauth2/',
  organizationName: 'polhem-dev',
  projectName: 'polhem-oauth2',
  trailingSlash: false,

  onBrokenLinks: 'throw',
  onBrokenAnchors: 'throw',

  markdown: {
    // The documents are CommonMark written for GitHub, not MDX, so `.md` files are parsed as CommonMark.
    format: 'detect',
    hooks: {
      onBrokenMarkdownLinks: 'throw',
      onBrokenMarkdownImages: 'throw',
    },
  },

  i18n: {
    defaultLocale: 'en',
    locales: ['en', 'zh-TW'],
    localeConfigs: {
      en: { label: 'English', htmlLang: 'en' },
      'zh-TW': { label: '繁體中文', htmlLang: 'zh-Hant-TW' },
    },
  },

  themes: [
    // Search runs in the browser, over an index that each locale's build writes (search-index.json).
    [
      '@easyops-cn/docusaurus-search-local',
      {
        hashed: true,
        indexBlog: false,
        docsRouteBasePath: 'docs',
        language: ['en', 'zh'],
        explicitSearchResultPath: true,
      },
    ],
  ],

  plugins: [
    // llms.txt (an index of the pages), llms-full.txt (the documents in one file) and a markdown copy of every page
    // next to its HTML (/docs/<page>.md), for language models. Each locale gets its own under its base URL. The "Copy
    // page" control (src/components/OpenInLlm) reads the markdown copies.
    [
      'docusaurus-plugin-llms',
      {
        docsDir: [{ path: 'generated/docs', routeBasePath: 'docs', label: 'Docs' }],
        generateMarkdownFiles: true,
        generateLLMsTxt: false,
        generateLLMsFullTxt: false,
        customLLMFiles: [
          {
            filename: 'llms.txt',
            includePatterns: ['generated/docs/**'],
            orderPatterns: llmsOrder,
            fullContent: false,
          },
          {
            filename: 'llms-full.txt',
            includePatterns: ['generated/docs/**'],
            ignorePatterns: ['generated/docs/changelogs/**'],
            orderPatterns: llmsOrder,
            fullContent: true,
          },
        ],
      },
    ],
  ],

  presets: [
    [
      'classic',
      /** @type {import('@docusaurus/preset-classic').Options} */
      ({
        docs: {
          // Filled by scripts/sync-docs.mjs from docs/en; the zh-TW copy goes to i18n/zh-TW.
          path: 'generated/docs',
          routeBasePath: 'docs',
          sidebarPath: './sidebars.js',
          // "Edit this page" opens the source under docs/, not the generated copy.
          editUrl: ({ locale, docPath }) => `${repoUrl}/edit/main/docs/${locale}/${docPath}`,
          editLocalizedFiles: true,
          showLastUpdateTime: true,
        },
        blog: false,
        theme: {
          customCss: './src/css/custom.css',
        },
      }),
    ],
  ],

  themeConfig:
    /** @type {import('@docusaurus/preset-classic').ThemeConfig} */
    ({
      navbar: {
        title: 'Polhem.OAuth2',
        items: [
          { type: 'docSidebar', sidebarId: 'docs', position: 'left', label: 'Docs' },
          { to: '/docs/guides/samples', activeBasePath: '/no-active-state', position: 'left', label: 'Samples' },
          { type: 'docSidebar', sidebarId: 'changelog', position: 'left', label: 'Changelog' },
          { type: 'search', position: 'right' },
          { type: 'localeDropdown', position: 'right' },
          { href: repoUrl, position: 'right', label: 'GitHub' },
        ],
      },
      footer: {
        style: 'light',
        links: [
          {
            title: 'Learn',
            items: [
              { label: 'Docs', to: '/docs' },
              { label: 'Samples', to: '/docs/guides/samples' },
            ],
          },
          {
            title: 'Project',
            items: [
              { label: 'GitHub', href: repoUrl },
              { label: 'NuGet', href: 'https://www.nuget.org/packages?q=Polhem.OAuth2' },
              { label: 'Polhem', href: 'https://polhem-dev.github.io/polhem/' },
            ],
          },
        ],
        copyright: 'MIT License.',
      },
      docs: {
        sidebar: { hideable: true },
      },
      prism: {
        theme: prismThemes.github,
        darkTheme: prismThemes.dracula,
        additionalLanguages: ['csharp', 'bash', 'json', 'powershell'],
      },
    }),
};

export default config;
