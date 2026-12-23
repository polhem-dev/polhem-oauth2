// Copies the public documents from docs/ at the repository root into the places Docusaurus reads, and writes the
// sidebars and the lists of the home page from the documentation index.
//
// docs/ is the only source. Everything this script writes is ignored by git (see website/.gitignore) and rewritten on
// every run, so a change made to a copy is lost; change the document under docs/ instead.
//
// On the way the documents are adapted to the site:
//   - The language switch line under the title is removed: the site has its own language menu, and the link would point
//     to the other locale's copy, which this locale's build cannot see.
//   - A relative link that leaves docs/<language>/ (to docs/adr/, samples/, the changelog) becomes a link to the file
//     on GitHub, since the site only holds docs/<language>/.
//   - The page gets a `description` front matter from its first paragraph of prose; see descriptions.mjs.
//
// The docs sidebar follows the numbered sections of docs/en/README.md: each section becomes a category holding the
// documents its table links to, in order. The category labels of the other languages come from the numbered sections of
// their own README.md, matched by position.
//
// With `--releases` it also writes the releases that extract-releases.sh checked out, into the folders Docusaurus reads
// versions from (versioned_docs/, versioned_sidebars/ and the zh-TW copies), and their names into versions.json, latest
// first. docusaurus.config.js gives each version its address. Their links that leave docs/ go to GitHub at the tag, and
// the home page lists the documents of the latest release. Without `--releases` the site has only the documents of the
// working tree, which is what `npm start` wants.
//
// It fails, and so does the build, on what Docusaurus does not check by itself: a link to a file of the repository that
// does not exist, a document that the index does not list, and a language whose documents or index differ from English.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { FileNotTrackedError, getFileCommitDate } from '@docusaurus/utils';
import { withDescription } from './descriptions.mjs';

const websiteDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const repoDir = path.resolve(websiteDir, '..');
const generatedDir = path.join(websiteDir, 'generated');
const releasesDir = path.join(generatedDir, 'releases');
const versionedDocsDir = path.join(websiteDir, 'versioned_docs');
const versionedSidebarsDir = path.join(websiteDir, 'versioned_sidebars');
const versionsFile = path.join(websiteDir, 'versions.json');
const homeFile = path.join(generatedDir, 'home.json');

const { values: options } = parseArgs({ options: { releases: { type: 'boolean', default: false } } });

const SOURCE_LANG = 'en';
const LANGS = [SOURCE_LANG, 'zh-TW'];
const GITHUB = 'https://github.com/polhem-dev/polhem-oauth2';
const CHANGELOG_DIR = 'changelogs';

// The translated copies, in the layout Docusaurus expects, with the translated sidebar labels in the JSON file of the
// same name next to each folder.
const translatedDocs = (lang, folder) => path.join(websiteDir, 'i18n', lang, 'docusaurus-plugin-content-docs', folder);

// A set of documents: where it comes from, the git ref its GitHub links name, and the folders it is written to.
function describeSet(name, root, ref, sourceTarget, folder, sidebarsFile) {
  const set = {
    name,
    root,
    docsDir: path.join(root, 'docs'),
    ref,
    targets: Object.fromEntries(LANGS.map((l) => [l, l === SOURCE_LANG ? sourceTarget : translatedDocs(l, folder)])),
    sidebarsFile,
  };
  set.indexes = Object.fromEntries(LANGS.map((lang) => [lang, readIndexSections(set, lang)]));
  return set;
}

const describeCurrent = () =>
  describeSet('main', repoDir, 'main', path.join(generatedDir, 'docs'), 'current', path.join(generatedDir, 'sidebars.json'));

const describeRelease = (version) =>
  describeSet(
    version,
    path.join(releasesDir, version),
    `v${version}`,
    path.join(versionedDocsDir, `version-${version}`),
    `version-${version}`,
    path.join(versionedSidebarsDir, `version-${version}-sidebars.json`),
  );

const problems = [];

const report = (set, problem) => problems.push(`${set.name}: ${problem}`);

const toPosix = (p) => p.split(path.sep).join('/');

function listFiles(dir, base = dir) {
  const out = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) out.push(...listFiles(full, base));
    else out.push(toPosix(path.relative(base, full)));
  }
  return out.sort((a, b) => a.localeCompare(b, 'en'));
}

// The switch line names the current language in bold and links the other one:
// `**English** | [繁體中文](...)` or `[English](...) | **繁體中文**`.
const SWITCH_LINE = /^(\*\*[^*]+\*\* \| \[[^\]]+\]\([^)]+\)|\[[^\]]+\]\([^)]+\) \| \*\*[^*]+\*\*)$/;

function removeSwitchLine(lines) {
  const title = lines.findIndex((l) => l.startsWith('# '));
  const at = lines.findIndex((l, i) => i > title && l.trim() !== '');
  if (title < 0 || at < 0 || !SWITCH_LINE.test(lines[at])) return lines;
  return lines.toSpliced(at, lines[at + 1] === '' ? 2 : 1);
}

// Rewrites a relative link target that leaves docs/<lang>/ to its GitHub URL. Targets inside stay as they are, and
// Docusaurus resolves them (a missing one fails the build).
function rewriteTarget(set, target, fileRel, lang) {
  if (/^([a-z][a-z0-9+.-]*:|#|\/)/i.test(target)) return target;
  const hashAt = target.indexOf('#');
  const pathPart = hashAt >= 0 ? target.slice(0, hashAt) : target;
  const hash = hashAt >= 0 ? target.slice(hashAt) : '';
  const langRoot = path.join(set.docsDir, lang);
  const resolved = path.resolve(path.dirname(path.join(langRoot, fileRel)), decodeURI(pathPart));
  if (!toPosix(path.relative(langRoot, resolved)).startsWith('../')) return target;
  if (!fs.existsSync(resolved)) {
    report(set, `docs/${lang}/${fileRel}: the link ${target} points to a file that does not exist.`);
    return target;
  }
  const kind = fs.statSync(resolved).isDirectory() ? 'tree' : 'blob';
  return `${GITHUB}/${kind}/${set.ref}/${encodeURI(toPosix(path.relative(set.root, resolved)))}${hash}`;
}

// The target of an inline link, `](target)` or `](target "title")`.
const LINK_TARGET = /(?<=\]\()[^()\s]+(?=[)\s])/g;

function rewriteLinks(set, lines, fileRel, lang) {
  let inFence = false;
  return lines.map((line) => {
    if (/^\s*```/.test(line)) inFence = !inFence;
    if (inFence) return line;
    return line.replace(LINK_TARGET, (target) => rewriteTarget(set, target, fileRel, lang));
  });
}

// The date of the last commit that changed a document. The copies are not tracked by git, so Docusaurus cannot find these
// dates itself; they are passed in front matter. A shallow clone only knows its own commits, so a build that shows the
// dates needs the full history. A document that is not committed yet gets today's date; without one, Docusaurus would ask
// git about the copy and fail.
async function lastUpdate(file) {
  try {
    const { date } = await getFileCommitDate(file, { age: 'newest' });
    return date.toISOString().slice(0, 10);
  } catch (error) {
    if (error instanceof FileNotTrackedError) return new Date().toISOString().slice(0, 10);
    throw error;
  }
}

function adaptDocument(set, text, fileRel, lang, date) {
  const lines = rewriteLinks(set, removeSwitchLine(text.split('\n')), fileRel, lang);
  lines.unshift('---', 'last_update:', `  date: ${date}`, '---', '');
  return withDescription(lines.join('\n'));
}

async function syncLanguage(set, lang) {
  const from = path.join(set.docsDir, lang);
  const to = set.targets[lang];
  fs.rmSync(to, { recursive: true, force: true });
  for (const rel of listFiles(from)) {
    const dest = path.join(to, rel);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    if (rel.endsWith('.md')) {
      const source = path.join(from, rel);
      const text = fs.readFileSync(source, 'utf8');
      fs.writeFileSync(dest, adaptDocument(set, text, rel, lang, await lastUpdate(source)));
    } else {
      fs.copyFileSync(path.join(from, rel), dest);
    }
  }
}

// Reads the numbered sections ("## 1. Kinds of application") of a language's index, with the link and the description
// of each table row in them.
function readIndexSections(set, lang) {
  const sections = [];
  let current = null;
  for (const line of fs.readFileSync(path.join(set.docsDir, lang, 'README.md'), 'utf8').split('\n')) {
    const heading = line.match(/^## \d+\. (.+)$/);
    if (heading) {
      current = { label: heading[1].trim(), rows: [] };
      sections.push(current);
    } else if (line.startsWith('## ')) {
      current = null;
    } else if (current) {
      const row = line.match(/^\| \[([^\]]+)\]\(([^)\s]+)\) \| ([^|]+)\|$/);
      if (row) current.rows.push({ title: row[1], file: row[2], text: row[3].trim() });
    }
  }
  return sections;
}

const docId = (rel) => rel.replace(/\.md$/, '');

const listedFiles = (set, lang) => set.indexes[lang].map((s) => s.rows.map((r) => r.file));

// Every document is listed in its language's index, except the index itself and the release notes, which have a sidebar
// of their own.
function checkIndex(set, lang) {
  const listed = new Set(listedFiles(set, lang).flat());
  const needsListing = (f) => f.endsWith('.md') && f !== 'README.md' && !f.startsWith(`${CHANGELOG_DIR}/`);
  for (const f of listFiles(path.join(set.docsDir, lang))) {
    if (needsListing(f) && !listed.has(f)) report(set, `docs/${lang}/README.md: ${f} is not listed in a numbered section.`);
  }
}

function reportMissing(set, lang, otherLang) {
  const files = new Set(listFiles(path.join(set.docsDir, lang)));
  for (const f of listFiles(path.join(set.docsDir, otherLang))) {
    if (!files.has(f)) report(set, `docs/${lang}/${f} is missing.`);
  }
}

function checkTranslation(set, lang) {
  reportMissing(set, lang, SOURCE_LANG);
  reportMissing(set, SOURCE_LANG, lang);
  if (JSON.stringify(listedFiles(set, lang)) !== JSON.stringify(listedFiles(set, SOURCE_LANG))) {
    report(set, `docs/${lang}/README.md: the numbered sections list other documents, or another order, than English.`);
  }
}

function writeSidebars({ docsDir, indexes, targets, sidebarsFile }) {
  const versionKey = (f) => path.basename(f, '.md').split('.').map((n) => n.padStart(6, '0')).join('.');
  const docs = [
    { type: 'doc', id: 'README' },
    ...indexes[SOURCE_LANG].map((s) => ({
      type: 'category',
      label: s.label,
      collapsed: false,
      items: s.rows.map((r) => ({ type: 'doc', id: docId(r.file) })),
    })),
  ];
  const changelog = listFiles(path.join(docsDir, SOURCE_LANG, CHANGELOG_DIR))
    .sort((a, b) => versionKey(b).localeCompare(versionKey(a)))
    .map((f) => ({ type: 'doc', id: `${CHANGELOG_DIR}/${docId(f)}`, label: docId(f) }));
  fs.mkdirSync(path.dirname(sidebarsFile), { recursive: true });
  fs.writeFileSync(sidebarsFile, JSON.stringify({ docs, changelog }, null, 2));

  for (const lang of Object.keys(targets)) {
    if (lang === SOURCE_LANG) continue;
    const messages = {};
    indexes[SOURCE_LANG].forEach((s, i) => {
      messages[`sidebar.docs.category.${s.label}`] = { message: indexes[lang][i].label };
    });
    fs.writeFileSync(`${targets[lang]}.json`, JSON.stringify(messages, null, 2));
  }
}

// The home page lists the documents of the first two sections: the kinds of application and the accounts.
function homeLists({ indexes }) {
  const rows = (section) => section.rows.map(({ title, file, text }) => ({ id: docId(file), title, text }));
  return Object.fromEntries(
    Object.entries(indexes).map(([lang, [applications, accounts]]) => [
      lang,
      { applications: rows(applications), accounts: rows(accounts) },
    ]),
  );
}

function removeReleases() {
  for (const out of [versionedDocsDir, versionedSidebarsDir, versionsFile]) fs.rmSync(out, { recursive: true, force: true });
  for (const lang of LANGS.filter((l) => l !== SOURCE_LANG)) {
    const dir = translatedDocs(lang, '');
    if (!fs.existsSync(dir)) continue;
    for (const name of fs.readdirSync(dir)) {
      if (name.startsWith('version-')) fs.rmSync(path.join(dir, name), { recursive: true, force: true });
    }
  }
}

// The checked-out releases, latest first.
function releaseVersions() {
  if (!options.releases) return [];
  const numeric = new Intl.Collator('en', { numeric: true });
  const versions = fs.existsSync(releasesDir) ? fs.readdirSync(releasesDir) : [];
  if (versions.length === 0) throw new Error('sync-docs: --releases needs extract-releases.sh to run first.');
  return versions.sort((a, b) => numeric.compare(b, a));
}

async function syncSet(set) {
  for (const lang of LANGS) checkIndex(set, lang);
  for (const lang of LANGS.filter((l) => l !== SOURCE_LANG)) checkTranslation(set, lang);
  await Promise.all(LANGS.map((lang) => syncLanguage(set, lang)));
}

removeReleases();
const current = describeCurrent();
const releases = releaseVersions().map(describeRelease);
const sets = [current, ...releases];
await Promise.all(sets.map(syncSet));
if (problems.length > 0) {
  for (const p of problems) console.error(`sync-docs: ${p}`);
  process.exit(1);
}
sets.forEach(writeSidebars);
if (releases.length > 0) fs.writeFileSync(versionsFile, JSON.stringify(releases.map((r) => r.name), null, 2));
// `shown` is what the home page lists, and links to at /docs. `current` lets it check a new document before its release.
fs.writeFileSync(homeFile, JSON.stringify({ shown: homeLists(releases[0] ?? current), current: homeLists(current) }, null, 2));
console.log(`sync-docs: copied the documents of ${sets.map((s) => s.name).join(', ')} into the site.`);
