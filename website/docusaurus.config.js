// @ts-check
import fs from 'node:fs';
import { themes as prismThemes } from 'prism-react-renderer';

const repoUrl = 'https://github.com/polhem-dev/polhem-oauth2';

// The releases on the site, latest first, written by scripts/sync-docs.mjs: the latest of each major version, or none in
// a build of the working tree alone (`npm run build`, `npm start`).
const versionsFile = new URL('./versions.json', import.meta.url);
const releases = fs.existsSync(versionsFile) ? JSON.parse(fs.readFileSync(versionsFile, 'utf8')) : [];

// Each set of documents with its folder and its address under the site. The latest release is at /docs, so a reader sees
// the documents of the packages on NuGet; the last release of an older major version is at /docs/1.x, and the documents
// of main, which may describe what is not released yet, are at /docs/next. Without releases main is at /docs.
const olderPath = (version) => `${version.split('.')[0]}.x`;
const documentSets = [
  ...releases.map((version, i) => ({
    version,
    path: i === 0 ? '' : olderPath(version),
    dir: `versioned_docs/version-${version}`,
  })),
  { version: 'current', path: releases.length > 0 ? 'next' : '', dir: 'generated/docs' },
];

const versions = {
  // The documents of main stay out of search engines, which would offer them next to the released ones.
  current: { label: 'Next', noIndex: releases.length > 0 },
  ...Object.fromEntries(
    releases.map((version, i) => [
      version,
      i === 0 ? { label: version, banner: 'none' } : { label: version, path: olderPath(version), banner: 'unmaintained' },
    ]),
  ),
};

// llms.txt lists the documents at /docs, and llms-<path>.txt each other set. The plugin writes the markdown copy of a page
// only when one of the files lists it, and "Copy page" needs the copy. The index comes first, the release notes last.
const llmsFiles = documentSets.flatMap(({ version, path, dir }) => {
  const orderPatterns = ['README.md', 'guides/**', 'providers/**', 'changelogs/**'].map((p) => `${dir}/${p}`);
  const index = { includePatterns: [`${dir}/**`], orderPatterns, fullContent: false };
  if (path !== '') {
    const name = version === 'current' ? 'unreleased' : version;
    const description = `The ${version === 'current' ? 'unreleased documents' : `documents of version ${version}`}.`;
    return [{ ...index, filename: `llms-${path}.txt`, title: `Polhem.OAuth2 (${name})`, description }];
  }
  return [
    { ...index, filename: 'llms.txt' },
    { ...index, filename: 'llms-full.txt', ignorePatterns: [`${dir}/changelogs/**`], fullContent: true },
  ];
});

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
        docsDir: documentSets.map(({ version, path, dir }) => ({
          path: dir,
          routeBasePath: path === '' ? 'docs' : `docs/${path}`,
          label: version === 'current' ? 'Docs' : version,
        })),
        generateMarkdownFiles: true,
        generateLLMsTxt: false,
        generateLLMsFullTxt: false,
        customLLMFiles: llmsFiles,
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
          // "Edit this page" opens the source under docs/, not the generated copy. A release cannot be edited.
          editUrl: ({ version, locale, docPath }) =>
            version === 'current' ? `${repoUrl}/edit/main/docs/${locale}/${docPath}` : undefined,
          editLocalizedFiles: true,
          showLastUpdateTime: true,
          lastVersion: releases[0] ?? 'current',
          versions,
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
          // A menu of the releases, once there is a second major version.
          ...(releases.length > 1
            ? [{ type: 'docsVersionDropdown', position: 'right', dropdownActiveClassDisabled: true, versions: releases }]
            : []),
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
              ...(releases.length > 0 ? [{ label: 'Unreleased docs', to: '/docs/next' }] : []),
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
