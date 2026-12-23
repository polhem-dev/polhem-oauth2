// Generates the API reference from the XML documentation comments of the packages under src/, and writes its sidebar.
//
// `docfx metadata` (pinned in .config/dotnet-tools.json) reads the projects and writes one markdown page per public type;
// it compiles them in memory, so nothing has to be built first. This script then turns its output into the pages of the
// site's `api` docs instance:
//   - The pages are grouped by package (generated/api/<Package>/). Each package gets an index page that lists its types
//     with their summaries, and the root index page lists the packages. docfx's namespace pages are dropped, and links
//     to them go to the namespace's section of the package index.
//   - The HTML docfx leaves in descriptions (<see cref> as <xref>, <c>, <para>, <list>, <code>) becomes markdown. A
//     reference to a type of another package links to its page, and one to a .NET type to learn.microsoft.com. An HTML
//     tag this script does not convert fails the run: the site parses the pages as CommonMark and would drop or show it.
//   - The anchors docfx puts in headings become heading ids, so links to a member keep working.
//   - The "Inherited Members" lists are removed: they repeat every member of every base type, mostly those of .NET. The
//     inheritance chain above them links to each base type.
//
// With `--releases` the reference is the one of the latest release that extract-releases.sh checked out, like the
// documents at /docs. The working tree is converted as well, without being written, so a comment that this script cannot
// convert fails the pull request that adds it, not the deployment after its release. Without `--releases` the reference
// is the one of the working tree.
//
// The reference is English only; see docusaurus.config.js. Everything this script writes is ignored by git.

import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { withDescription } from './descriptions.mjs';

const websiteDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const repoDir = path.resolve(websiteDir, '..');
const generatedDir = path.join(websiteDir, 'generated');
const apiDir = path.join(generatedDir, 'api');
const sidebarFile = path.join(generatedDir, 'api-sidebars.json');
const versionsFile = path.join(websiteDir, 'versions.json');

const { values: options } = parseArgs({ options: { releases: { type: 'boolean', default: false } } });

const LEARN = 'https://learn.microsoft.com/dotnet/api/';
const NUGET = 'https://www.nuget.org/packages/';
const GITHUB_TREE = 'https://github.com/polhem-dev/polhem-oauth2/tree/';
const PLURALS = { Class: 'Classes', Struct: 'Structs', Interface: 'Interfaces', Enum: 'Enums', Delegate: 'Delegates' };

const unescapeMd = (s) => s.replace(/\\(.)/g, '$1');
const escapeMd = (s) => s.replace(/[[\]\\*_<>]/g, String.raw`\$&`);
const idOf = (uid) => uid.replace(/[^A-Za-z0-9]/g, '_');
const byName = (a, b) => a.name.localeCompare(b.name, 'en');

const ENTITIES = { '&lt;': '<', '&gt;': '>', '&quot;': '"', '&#39;': "'", '&amp;': '&' };
const decodeEntities = (s) => s.replace(/&(?:lt|gt|quot|#39|amp);/g, (entity) => ENTITIES[entity]);

function inlineCode(text) {
  const code = decodeEntities(text);
  return code.includes('`') ? `\`\` ${code} \`\`` : `\`${code}\``;
}

// Every project under src/ is a package. Polhem.OAuth2 comes first, since the others build on it.
function readPackages(root) {
  const srcDir = path.join(root, 'src');
  return fs
    .readdirSync(srcDir)
    .map((name) => ({ name, csproj: path.join(srcDir, name, `${name}.csproj`) }))
    .filter(({ csproj }) => fs.existsSync(csproj))
    .map(({ name, csproj }) => {
      const description = /<Description>([^<]*)<\/Description>/.exec(fs.readFileSync(csproj, 'utf8'));
      if (!description) throw new Error(`sync-api: ${name} has no <Description>.`);
      return { name, description: decodeEntities(description[1].trim()) };
    })
    .sort(byName);
}

// Every target framework of a package has the same public API (one PublicAPI.Shipped.txt), so docfx may take any.
function runDocfx(root, packages, workDir) {
  fs.rmSync(workDir, { recursive: true, force: true });
  fs.mkdirSync(workDir, { recursive: true });
  const files = packages.map(({ name }) => `${name}/${name}.csproj`);
  const metadata = [{ src: [{ src: path.join(root, 'src'), files }], dest: 'out', outputFormat: 'markdown' }];
  const configFile = path.join(workDir, 'docfx.json');
  fs.writeFileSync(configFile, JSON.stringify({ metadata }, null, 2));
  // `dotnet` comes from PATH, as `node` and `npm` do.
  execFileSync('dotnet', ['tool', 'run', 'docfx', 'metadata', configFile, '--logLevel', 'error'], {
    cwd: repoDir,
    stdio: 'inherit',
  });
  return path.join(workDir, 'out');
}

// Reads docfx's pages: the types by file name, the namespaces by file name, and which type holds each heading anchor.
function readDocfxPages(outDir) {
  const types = new Map();
  const namespaces = new Map();
  const anchors = new Map();
  for (const file of fs.readdirSync(outDir).filter((f) => f.endsWith('.md'))) {
    const base = file.slice(0, -3);
    const text = fs.readFileSync(path.join(outDir, file), 'utf8');
    const title = /^# <a id="([^"]+)"><\/a> (\w+) (.*)$/m.exec(text);
    if (!title) throw new Error(`sync-api: a docfx page without the expected title: ${file}`);
    const [, id, kind, name] = title;
    if (kind === 'Namespace') {
      namespaces.set(base, unescapeMd(name));
      continue;
    }
    if (!(kind in PLURALS)) throw new Error(`sync-api: unknown kind of type in ${file}: ${kind}`);
    const assembly = /^Assembly: (\S+)\.dll/m.exec(text);
    const namespace = /^Namespace: \[([^\]]+)\]/m.exec(text);
    if (!assembly || !namespace) throw new Error(`sync-api: a type page without its namespace or assembly: ${file}`);
    types.set(base, { base, id, kind, name: unescapeMd(name), pkg: assembly[1], namespace: unescapeMd(namespace[1]), text });
    for (const [, anchor] of text.matchAll(/<a id="([^"]+)"><\/a>/g)) anchors.set(anchor, base);
  }
  return { types, namespaces, anchors };
}

// The links between the pages of one reference.
class Links {
  constructor({ types, namespaces, anchors }) {
    this.types = types;
    this.namespaces = namespaces;
    this.anchors = anchors;
  }

  // The title of a page has no anchor of its own on the site, so a link to the type itself drops docfx's anchor.
  toType(base, anchor) {
    const type = this.types.get(base);
    return `../${type.pkg}/${base}.md${anchor && anchor !== type.id ? `#${anchor}` : ''}`;
  }

  toNamespace(namespace, fromPkg) {
    const packages = [...this.types.values()].filter((t) => t.namespace === namespace).map((t) => t.pkg);
    return `../${packages.includes(fromPkg) ? fromPkg : packages[0]}/index.md#${idOf(namespace)}`;
  }

  // The page of a cref: a type, a member, or for an overload group its first overload.
  resolve(uid) {
    const base = uid.replaceAll('`', '-');
    if (this.types.has(base)) return { href: this.toType(base), member: false };
    const id = idOf(uid);
    const anchor = this.anchors.has(id) ? id : [...this.anchors.keys()].find((a) => a.startsWith(`${id}_`));
    return anchor ? { href: this.toType(this.anchors.get(anchor), anchor), member: true } : null;
  }

  fromCref(encodedUid, inner) {
    const uid = decodeURIComponent(decodeEntities(encodedUid));
    const plain = uid.replace(/\(.*$/, '');
    const parts = plain.replace(/`+\d+/g, '').split('.');
    const target = this.resolve(uid);
    if (target) return `[${inner || parts.slice(target.member ? -2 : -1).join('.')}](${target.href})`;
    const text = inner || parts.at(-1);
    if (!/^(System|Microsoft)\./.test(uid)) return inlineCode(text);
    return `[${text}](${LEARN}${plain.replaceAll('`', '-').toLowerCase()})`;
  }

  // A link of docfx to another of its pages, `Name.md#anchor`, with its target escaped as markdown.
  rewrite(whole, text, target, fromPkg) {
    const page = /^([^/#:]+)\.md(?:#(.*))?$/.exec(unescapeMd(target));
    if (!page) return whole;
    const [, base, anchor] = page;
    if (this.types.has(base)) return `[${text}](${this.toType(base, anchor)})`;
    if (this.namespaces.has(base)) return `[${text}](${this.toNamespace(this.namespaces.get(base), fromPkg)})`;
    return text;
  }

  // docfx does not link the type of a parameter or a return value when another package declares it. Those types stand
  // on a line that starts with a space (a value) or with the parameter's name in code.
  linkPlainTypes(line, fromPkg) {
    if (!/^(?: \S|`\w+` )/.test(line)) return line;
    return line
      .split(/(\[(?:\\.|[^\]\\])*\]\([^)\s]*\)|`[^`]*`)/)
      .map((part, i) => (i % 2 === 1 ? part : part.replace(/\b[A-Z]\w+\b/g, (name) => this.typeByName(name, fromPkg))))
      .join('');
  }

  typeByName(name, fromPkg) {
    const candidates = [...this.types.values()].filter((t) => t.name === name);
    const type = candidates.find((t) => t.pkg === fromPkg) ?? (candidates.length === 1 ? candidates[0] : null);
    return type ? `[${name}](${this.toType(type.base)})` : name;
  }
}

const LEFTOVER =
  /<\/?(?:a|b|br|c|code|description|div|em|h[1-6]|i|img|item|li|list|ol|p|para|pre|see|seealso|span|strong|table|td|term|th|tr|ul|xref)\b[^>]*>/;

function convertLists(text) {
  const open = [];
  return text.replace(/<(\/?)(ul|ol|li)>/g, (_, close, tag) => {
    if (tag === 'li') return close ? '' : `\n${'   '.repeat(open.length - 1)}${open.at(-1) === 'ol' ? '1.' : '-'} `;
    if (close) open.pop();
    else open.push(tag);
    return '\n\n';
  });
}

function convertPage(type, links) {
  // Code is taken out first and put back last, so that no replacement below changes it.
  const blocks = [];
  const keep = (block) => `\u0000${blocks.push(block) - 1}\u0000`;

  let text = type.text
    .replace(/^```[\s\S]*?^```$/gm, keep)
    .replace(/<pre><code(?: class="lang-(\w+)")?>([\s\S]*?)<\/code><\/pre>/g, (_, lang, code) =>
      `\n\n${keep(`\`\`\`${lang ?? ''}\n${decodeEntities(code)}\n\`\`\``)}\n\n`,
    )
    .replace(/^#### Inherited Members\n[\s\S]*?(?=^#|$(?![\s\S]))/gm, '')
    .replace(/^# <a id="[^"]+"><\/a> /m, '# ')
    .replace(/^(#{2,6}) <a id="([^"]+)"><\/a> (.*)$/gm, '$1 $3 {#$2}')
    .replace(/\[((?:\\.|[^\]\\])*)\]\(((?:\\.|[^)\\\s])+)\)/g, (whole, linkText, target) =>
      links.rewrite(whole, linkText, target, type.pkg),
    )
    .replace(/^Assembly: (\S+) *$/m, `Package: [${type.pkg}](index.md)  \nAssembly: $1`);
  text = text
    .split('\n')
    .map((line) => links.linkPlainTypes(line, type.pkg))
    .join('\n')
    .replace(/<xref href="([^"]+)"[^>]*>([\s\S]*?)<\/xref>/g, (_, uid, inner) => links.fromCref(uid, inner))
    .replace(/<code(?: class="[^"]*")?>([\s\S]*?)<\/code>/g, (_, code) => keep(inlineCode(code)))
    .replace(/<a href="([^"]+)">([\s\S]*?)<\/a>/g, '[$2]($1)')
    .replace(/<\/?p>/g, '\n\n');
  text = convertLists(text);

  const leftover = LEFTOVER.exec(text);
  if (leftover) throw new Error(`sync-api: ${type.base} has HTML that is not converted: ${leftover[0]}`);

  return `${text
    .replace(/[ \t]+\n\n/g, '\n\n')
    .replace(/\n{3,}/g, '\n\n')
    .replace(/\u0000(\d+)\u0000/g, (_, n) => blocks[Number(n)])
    .trim()}\n`;
}

// The summary is the first paragraph under the namespace, package and assembly lines.
function summaryOf(page) {
  const [, summary] = page.slice(page.indexOf('\nAssembly: ') + 1).split('\n\n');
  return /^(```|#)/.test(summary) ? '' : summary.replaceAll('\n', ' ');
}

function readReference(root, name) {
  const packages = readPackages(root);
  const pages = readDocfxPages(runDocfx(root, packages, path.join(generatedDir, 'docfx', name)));
  const links = new Links(pages);
  const types = [...pages.types.values()].sort(byName);
  for (const type of types) {
    type.page = convertPage(type, links);
    type.summary = summaryOf(type.page);
  }
  const empty = packages.find((pkg) => !types.some((t) => t.pkg === pkg.name));
  if (empty) throw new Error(`sync-api: docfx wrote no page for ${empty.name}.`);
  return { packages, types };
}

function packageIndex(pkg, types, ref) {
  const lines = [`# ${pkg.name}`, '', pkg.description, ''];
  lines.push(`[NuGet](${NUGET}${pkg.name}) · [Source](${GITHUB_TREE}${ref}/src/${pkg.name})`, '');
  for (const namespace of namespacesOf(types)) {
    lines.push(`## ${namespace} {#${idOf(namespace)}}`, '');
    for (const [kind, plural] of Object.entries(PLURALS)) {
      const ofKind = types.filter((t) => t.namespace === namespace && t.kind === kind);
      if (ofKind.length === 0) continue;
      lines.push(`### ${plural}`, '');
      lines.push(...ofKind.map((t) => `- [${escapeMd(t.name)}](${t.base}.md)${t.summary ? `: ${t.summary}` : ''}`), '');
    }
  }
  return lines.join('\n');
}

const namespacesOf = (types) => [...new Set(types.map((t) => t.namespace))].sort((a, b) => a.localeCompare(b, 'en'));

function writeReference({ packages, types }, ref) {
  const write = (file, text) => {
    fs.mkdirSync(path.dirname(path.join(apiDir, file)), { recursive: true });
    fs.writeFileSync(path.join(apiDir, file), withDescription(text));
  };
  fs.rmSync(apiDir, { recursive: true, force: true });

  const sidebar = [{ type: 'doc', id: 'index', label: 'Overview' }];
  const overview = [
    '# API reference',
    '',
    'The public types of each package, generated from their XML documentation comments. The guides in the documentation',
    'show how to use them.',
    '',
  ];
  for (const pkg of packages) {
    const own = types.filter((t) => t.pkg === pkg.name);
    overview.push(`- [${pkg.name}](${pkg.name}/index.md): ${pkg.description}`);
    write(`${pkg.name}/index.md`, packageIndex(pkg, own, ref));
    for (const type of own) write(`${pkg.name}/${type.base}.md`, type.page);
    sidebar.push({
      type: 'category',
      label: pkg.name,
      collapsed: false,
      link: { type: 'doc', id: `${pkg.name}/index` },
      items: own.map((t) => ({ type: 'doc', id: `${pkg.name}/${t.base}`, label: t.name })),
    });
  }
  write('index.md', `${overview.join('\n')}\n`);
  fs.writeFileSync(sidebarFile, JSON.stringify({ api: sidebar }, null, 2));
}

execFileSync('dotnet', ['tool', 'restore'], { cwd: repoDir, stdio: 'inherit' });
let reference = readReference(repoDir, 'main');
let ref = 'main';
if (options.releases) {
  const [latest] = JSON.parse(fs.readFileSync(versionsFile, 'utf8'));
  reference = readReference(path.join(generatedDir, 'releases', latest), latest);
  ref = `v${latest}`;
}
writeReference(reference, ref);
console.log(`sync-api: wrote the API reference of ${ref}, ${reference.types.length} types.`);
