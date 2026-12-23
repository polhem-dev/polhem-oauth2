# Documentation website hosting

The documentation website is `website/`, a Docusaurus site built from the documents under `docs/`. It is published to
GitHub Pages at <https://polhem-dev.github.io/polhem-oauth2/>, and shows the documents of `main`.

`website/` holds no documents. `website/scripts/sync-docs.mjs` copies `docs/en` and `docs/zh-TW` into the site before
every start and build. Its header lists what it changes on the way, how the sidebar and the home page follow the
documentation index, and which mistakes fail the build. A document is changed under `docs/`, never in the copy.

## Search and pages for language models

Search runs in the browser, over an index that each language's build writes; nothing is sent to a search service. The
build also writes `llms.txt`, `llms-full.txt` and a Markdown copy of every page. Both are configured in
`website/docusaurus.config.js`.

## Building it locally

```bash
cd website
npm ci
npm start              # English, with live reload; npm run start:zh-TW for Traditional Chinese
npm run build          # both languages into website/build
npm run serve          # serves the built site
```

`npm start` serves one language at a time and has no search index, so the language menu and the search only work on a
built site.

## Overridden dependencies

`overrides` in `website/package.json` replaces versions that have known vulnerabilities and that Docusaurus or a plugin
still asks for. The packages run only while the site is built or previewed. Most of the overrides cross a major version
that the dependent package does not declare support for, so after changing one, build the site, compare a page and the
search with the published site, and check that `npm start` still reloads after an edit.

Remove an override when `npm ls <package>` shows a patched version without it. `domutils` is not overridden: its patched
version, 4, makes the build fail, because packages that Docusaurus uses still need version 2 or 3.

## Workflows

| Workflow | When | What |
|----------|------|------|
| `docs-check.yml` | every pull request and every push to `main` | builds the site |
| `docs-website.yml` | a push to `main` that changes what the site is built from (the `paths` of the workflow), or by hand | builds the site and deploys it |

## Repository settings

These live in the repository's settings, not in a file, so they are recorded here.

| Setting | Value | Why |
|---------|-------|-----|
| Settings > Pages > Source | GitHub Actions | `docs-website.yml` uploads the built site; nothing is committed to a `gh-pages` branch |
| Settings > Environments > `github-pages` | created by GitHub when Pages is enabled; deploys only from `main` | `docs-website.yml` deploys to it |

To take the site down, unpublish it in Settings > Pages.
