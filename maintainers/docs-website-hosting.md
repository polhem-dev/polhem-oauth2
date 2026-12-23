# Documentation website hosting

The documentation website is `website/`, a Docusaurus site built from the documents under `docs/` and the XML
documentation comments under `src/`. It is published to GitHub Pages at <https://docs.polhem.dev/polhem-oauth2/>.

`website/` holds no documents. `website/scripts/sync-docs.mjs` copies `docs/en` and `docs/zh-TW` into the site before
every start and build. Its header lists what it changes on the way, how the sidebar and the home page follow the
documentation index, and which mistakes fail the build. A document is changed under `docs/`, never in the copy.

## API reference

`/api` has one page for each public type, generated from the XML documentation comments. `website/scripts/run-docfx.sh`
runs `docfx metadata`, pinned in `.config/dotnet-tools.json`, and `website/scripts/sync-api.mjs` turns the output into
pages of the site; its header lists what it changes. docfx reads the projects with the .NET SDK, so building the site needs the SDK of `global.json` as
well as Node. It also reads `Polhem.OAuth2.AspNet`, which targets .NET Framework, on Linux and macOS.

- It is the reference of the latest release, like `/docs`, so a corrected comment appears with the next release. The
  build converts the comments of the working tree as well, without publishing them, so that one it cannot show fails the
  pull request.
- It is in English only. The Traditional Chinese site links to the English pages.
- There is no reference of an older major version, or of `main`.

## Versions

| Address | Documents |
|---------|-----------|
| `/docs` | the latest release, so a reader sees the documents of the packages on NuGet |
| `/api` | the API reference of the latest release |
| `/docs/next` | `main`, under a banner that says they are unreleased; linked from the footer and kept out of search engines |
| `/docs/1.x` | once 2.x is released, the last 1.x release; a version menu appears with it |

The site keeps one release of each major version, the latest, so that the minor releases of 1.x do not pile up. The
changelog still lists every release. `website/scripts/extract-releases.sh` picks the releases from the tags; nothing of
them is committed. v1.7.0 is the exception it describes: that tag has no documentation index.

A correction to a document reaches `/docs` with the next release, because `/docs` shows the documents as they were
tagged. A release is shown in the current site, so a change to `website/` that its documents do not build with fails the
pull request check.

## Search and pages for language models

Search runs in the browser, over an index that each language's build writes; nothing is sent to a search service. The
build also writes `llms.txt` and `llms-full.txt` for `/docs`, `llms-next.txt` for `/docs/next`, `llms-api.txt` for
`/api`, and a Markdown copy of every page. Both are configured in `website/docusaurus.config.js`.

## Building it locally

```bash
cd website
npm ci
npm start              # English, with live reload; npm run start:zh-TW for Traditional Chinese
npm run build          # both languages into website/build, with the documents of the working tree at /docs
npm run build:releases # the site as it is published, with the releases; needs the tags (git fetch --tags)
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
| `docs-website.yml` | a push to `main` that changes what the site is built from (the `paths` of the workflow), after `nuget-publish.yml` succeeds (a new release), or by hand | builds the site and deploys it |

## Repository settings

These live in the repository's settings, not in a file, so they are recorded here.

| Setting | Value | Why |
|---------|-------|-----|
| Settings > Pages > Source | GitHub Actions | `docs-website.yml` uploads the built site; nothing is committed to a `gh-pages` branch |
| Settings > Environments > `github-pages` | created by GitHub when Pages is enabled; deploys only from `main` | `docs-website.yml` deploys to it |

To take the site down, unpublish it in Settings > Pages.

## The shared domain

`docs.polhem.dev` belongs to the organization's own site, the repository `polhem-dev/polhem-dev.github.io`: a DNS `CNAME`
record points the name to `polhem-dev.github.io`, and the custom domain is set in the Pages settings of that repository.
GitHub then serves every project site of the organization that has no domain of its own under it, at the name of its
repository, which is why `baseUrl` is `/polhem-oauth2/`.

Do not set a custom domain in this repository. The site would leave the shared address.

GitHub redirects the old `polhem-dev.github.io/polhem-oauth2/` addresses.
