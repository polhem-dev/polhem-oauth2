// @ts-check
import fs from 'node:fs';
import { themes as prismThemes } from 'prism-react-renderer';

const repoUrl = 'https://github.com/polhem-dev/polhem-oauth2';
const siteUrl = 'https://docs.polhem.dev';
const baseUrl = '/polhem-oauth2/';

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

// The API reference (scripts/sync-api.mjs) is written in English only, so its docs instance is built in the English
// locale alone. Docusaurus sets this variable to the locale it is building.
const buildsApi = (process.env.DOCUSAURUS_CURRENT_LOCALE ?? 'en') === 'en';

// llms-api.txt lists every type, and llms.txt points to it, so that the types do not bury the documents.
const llmsApiFile = {
  filename: 'llms-api.txt',
  title: 'Polhem.OAuth2 API reference',
  description: 'The public types of each Polhem.OAuth2 package, generated from their XML documentation comments.',
  includePatterns: ['generated/api/**'],
  fullContent: false,
};
const llmsApiNote = `The API reference${buildsApi ? '' : ', in English,'} is listed in [llms-api.txt](${siteUrl}${baseUrl}llms-api.txt).`;

// llms.txt lists the documents at /docs, and llms-<path>.txt each other set. The plugin writes the markdown copy of a page
// only when one of the files lists it, and "Copy page" needs the copy. The index comes first, the release notes last.
const llmsFiles = documentSets.flatMap(({ version, path, dir }) => {
  const orderPatterns = ['README.md', 'guides/**', 'providers/**', 'changelogs/**'].map((p) => `${dir}/${p}`);
  const index = { includePatterns: [`${dir}/**`], orderPatterns, fullContent: false };
  if (path !== '') {
    const name = version === 'current' ? 'unreleased' : version;
    const documents = version === 'current' ? 'unreleased documents' : `documents of version ${version}`;
    const description = `The ${documents}.`;
    return [{ ...index, filename: `llms-${path}.txt`, title: `Polhem.OAuth2 (${name})`, description }];
  }
  return [
    { ...index, filename: 'llms.txt', rootContent: llmsApiNote },
    { ...index, filename: 'llms-full.txt', ignorePatterns: [`${dir}/changelogs/**`], fullContent: true },
  ];
});

/** @type {import('@docusaurus/types').Config} */
const config = {
  title: 'Polhem.OAuth2',
  tagline: 'Sign in with OAuth2 and OpenID Connect from every kind of .NET application',
  // The address has the same structure as the Polhem documentation website: the repository name, then the page.
  url: siteUrl,
  baseUrl,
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
        docsRouteBasePath: ['docs', 'api'],
        language: ['en', 'zh'],
        explicitSearchResultPath: true,
      },
    ],
  ],

  plugins: [
    ...(buildsApi
      ? [
          [
            '@docusaurus/plugin-content-docs',
            {
              id: 'api',
              path: 'generated/api',
              routeBasePath: 'api',
              sidebarPath: './sidebars-api.js',
              numberPrefixParser: false,
            },
          ],
        ]
      : []),
    // llms.txt (an index of the pages), llms-full.txt (the documents in one file) and a markdown copy of every page
    // next to its HTML (/docs/<page>.md), for language models. Each locale gets its own under its base URL. The "Copy
    // page" control (src/components/OpenInLlm) reads the markdown copies.
    [
      'docusaurus-plugin-llms',
      {
        docsDir: [
          ...documentSets.map(({ version, path, dir }) => ({
            path: dir,
            routeBasePath: path === '' ? 'docs' : `docs/${path}`,
            label: version === 'current' ? 'Docs' : version,
          })),
          ...(buildsApi ? [{ path: 'generated/api', routeBasePath: 'api', label: 'API' }] : []),
        ],
        generateMarkdownFiles: true,
        generateLLMsTxt: false,
        generateLLMsFullTxt: false,
        customLLMFiles: buildsApi ? [...llmsFiles, llmsApiFile] : llmsFiles,
      },
    ],
  ],

  // Sends an API page opened under another locale, from the language menu, to its English address.
  clientModules: ['./src/clientModules/apiLocaleRedirect.js'],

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
          buildsApi
            ? { type: 'docSidebar', docsPluginId: 'api', sidebarId: 'api', position: 'left', label: 'API' }
            : // `pathname://` makes it a plain link to a page outside this locale's build. Such a link counts as external,
              // so `target` keeps it in the same tab, and `html` in place of `label` leaves out the external-link icon.
              { href: `pathname://${baseUrl}api`, autoAddBaseUrl: false, target: '_self', position: 'left', html: 'API' },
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
              { label: 'Polhem', href: 'https://docs.polhem.dev/polhem/' },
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
