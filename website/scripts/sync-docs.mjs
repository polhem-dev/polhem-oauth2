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
// It fails, and so does the build, on what Docusaurus does not check by itself: a link to a file of the repository that
// does not exist, a document that the index does not list, and a language whose documents or index differ from English.

import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { withDescription } from './descriptions.mjs';

const websiteDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const repoDir = path.resolve(websiteDir, '..');
const docsDir = path.join(repoDir, 'docs');
const generatedDir = path.join(websiteDir, 'generated');

const SOURCE_LANG = 'en';
const GITHUB_BLOB = 'https://github.com/polhem-dev/polhem-oauth2/blob/main/';
const GITHUB_TREE = 'https://github.com/polhem-dev/polhem-oauth2/tree/main/';
const CHANGELOG_DIR = 'changelogs';

// The output folder of each language. Other locales follow the layout Docusaurus expects for translated docs, with the
// translated sidebar labels in the JSON file of the same name next to the folder.
const targets = {
  en: path.join(generatedDir, 'docs'),
  'zh-TW': path.join(websiteDir, 'i18n', 'zh-TW', 'docusaurus-plugin-content-docs', 'current'),
};

const problems = [];

const toPosix = (p) => p.split(path.sep).join('/');

function listFiles(dir, base = dir) {
  const out = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) out.push(...listFiles(full, base));
    else out.push(toPosix(path.relative(base, full)));
  }
  return out.sort();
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
function rewriteTarget(target, fileRel, lang) {
  if (/^([a-z][a-z0-9+.-]*:|#|\/)/i.test(target)) return target;
  const hashAt = target.indexOf('#');
  const pathPart = hashAt >= 0 ? target.slice(0, hashAt) : target;
  const hash = hashAt >= 0 ? target.slice(hashAt) : '';
  const langRoot = path.join(docsDir, lang);
  const resolved = path.resolve(path.dirname(path.join(langRoot, fileRel)), decodeURI(pathPart));
  if (!toPosix(path.relative(langRoot, resolved)).startsWith('../')) return target;
  if (!fs.existsSync(resolved)) {
    problems.push(`docs/${lang}/${fileRel}: the link ${target} points to a file that does not exist.`);
    return target;
  }
  const base = fs.statSync(resolved).isDirectory() ? GITHUB_TREE : GITHUB_BLOB;
  return base + encodeURI(toPosix(path.relative(repoDir, resolved))) + hash;
}

const INLINE_LINK = /(\[(?:[^\]\\]|\\.)*\]\()([^)\s]+)((?:\s+"[^"]*")?\))/g;

function rewriteLinks(lines, fileRel, lang) {
  let inFence = false;
  return lines.map((line) => {
    if (/^\s*```/.test(line)) inFence = !inFence;
    if (inFence) return line;
    return line.replace(INLINE_LINK, (_, open, target, close) => open + rewriteTarget(target, fileRel, lang) + close);
  });
}

// The date of the last commit that touched each file under docs/, keyed by its path relative to the repository.
// The copies are not tracked by git, so Docusaurus cannot find these dates itself; they are passed in front matter.
// A shallow clone only knows its own commits, so a build that shows the dates needs the full history.
function readLastUpdates() {
  const output = execFileSync('git', ['log', '--format=@%cs', '--name-only', '--', 'docs'], {
    cwd: repoDir,
    encoding: 'utf8',
    maxBuffer: 64 * 1024 * 1024,
  });
  const dates = new Map();
  let date = null;
  for (const line of output.split('\n')) {
    if (line.startsWith('@')) date = line.slice(1);
    else if (line !== '' && !dates.has(line)) dates.set(line, date);
  }
  return dates;
}

const lastUpdates = readLastUpdates();

function adaptDocument(text, fileRel, lang) {
  const lines = rewriteLinks(removeSwitchLine(text.split('\n')), fileRel, lang);
  // A document that is not committed yet has no date; without one, Docusaurus would ask git about the copy and fail.
  const date = lastUpdates.get(`docs/${lang}/${fileRel}`) ?? new Date().toISOString().slice(0, 10);
  lines.unshift('---', 'last_update:', `  date: ${date}`, '---', '');
  return withDescription(lines.join('\n'));
}

function syncLanguage(lang) {
  const from = path.join(docsDir, lang);
  const to = targets[lang];
  fs.rmSync(to, { recursive: true, force: true });
  for (const rel of listFiles(from)) {
    const dest = path.join(to, rel);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    if (rel.endsWith('.md')) {
      fs.writeFileSync(dest, adaptDocument(fs.readFileSync(path.join(from, rel), 'utf8'), rel, lang));
    } else {
      fs.copyFileSync(path.join(from, rel), dest);
    }
  }
}

// Reads the numbered sections ("## 1. Kinds of application") of a language's index, with the link and the description
// of each table row in them.
function readIndexSections(lang) {
  const sections = [];
  let current = null;
  for (const line of fs.readFileSync(path.join(docsDir, lang, 'README.md'), 'utf8').split('\n')) {
    const heading = line.match(/^## (\d+)\.\s+(.+)$/);
    if (heading) {
      current = { label: heading[2].trim(), rows: [] };
      sections.push(current);
    } else if (line.startsWith('## ')) {
      current = null;
    } else if (current) {
      const row = line.match(/^\| \[([^\]]+)\]\(([^)\s]+)\) \| (.+) \|$/);
      if (row) current.rows.push({ title: row[1], file: row[2], text: row[3] });
    }
  }
  return sections;
}

const indexes = Object.fromEntries(Object.keys(targets).map((lang) => [lang, readIndexSections(lang)]));
const docId = (rel) => rel.replace(/\.md$/, '');

function checkIndexes() {
  const outline = (lang) => JSON.stringify(indexes[lang].map((s) => s.rows.map((r) => r.file)));
  const enFiles = listFiles(path.join(docsDir, SOURCE_LANG));
  for (const lang of Object.keys(targets)) {
    const listed = new Set(indexes[lang].flatMap((s) => s.rows.map((r) => r.file)));
    const files = listFiles(path.join(docsDir, lang));
    for (const f of files) {
      if (f.endsWith('.md') && f !== 'README.md' && !f.startsWith(`${CHANGELOG_DIR}/`) && !listed.has(f)) {
        problems.push(`docs/${lang}/README.md: ${f} is not listed in a numbered section.`);
      }
    }
    if (lang === SOURCE_LANG) continue;
    for (const f of enFiles) if (!files.includes(f)) problems.push(`docs/${lang}/${f} is missing.`);
    for (const f of files) if (!enFiles.includes(f)) problems.push(`docs/${SOURCE_LANG}/${f} is missing.`);
    if (outline(lang) !== outline(SOURCE_LANG)) {
      problems.push(`docs/${lang}/README.md: the numbered sections list other documents, or another order, than English.`);
    }
  }
}

function writeSidebars() {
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
  fs.writeFileSync(path.join(generatedDir, 'sidebars.json'), JSON.stringify({ docs, changelog }, null, 2));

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
function writeHomeLists() {
  const rows = (section) => section.rows.map(({ title, file, text }) => ({ id: docId(file), title, text }));
  const lists = Object.fromEntries(
    Object.entries(indexes).map(([lang, [applications, accounts]]) => [
      lang,
      { applications: rows(applications), accounts: rows(accounts) },
    ]),
  );
  fs.writeFileSync(path.join(generatedDir, 'home.json'), JSON.stringify(lists, null, 2));
}

checkIndexes();
for (const lang of Object.keys(targets)) syncLanguage(lang);
if (problems.length > 0) {
  for (const p of problems) console.error(`sync-docs: ${p}`);
  process.exit(1);
}
writeSidebars();
writeHomeLists();
console.log('sync-docs: copied docs/ into the site.');
