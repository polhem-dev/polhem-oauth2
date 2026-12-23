// Gives a generated page a `description` front matter, taken from its first paragraph of prose. It becomes the page's
// meta description and its summary in llms.txt. sync-docs.mjs and sync-api.mjs call this on every page they write.
//
// A paragraph is skipped when it is not prose: a heading, a paragraph made of links only, the lines that name the
// namespace of an API page, HTML, a code fence, a table, an image or an admonition. Links keep only their text, and a long paragraph is cut after the last sentence that fits.

const MAX_LENGTH = 300;
const LINK = /\[([^[\]]*)\]\([^()]*\)/g;

function isProse(paragraph) {
  if (/^(#|<|```|~~~|\||!\[|:::)/.test(paragraph)) return false;
  if (paragraph.startsWith('Namespace: ')) return false;
  return paragraph.replace(LINK, '').replace(/[\s·|]/g, '') !== '';
}

function plainText(paragraph) {
  return paragraph
    .split('\n')
    .map((l) => l.replace(/^>\s?/, '').trim())
    .join(' ')
    .replace(LINK, '$1')
    .replace(/\\([[\]\\*_<>()])/g, '$1')
    .replace(/\s+/g, ' ')
    .trim();
}

function shorten(text) {
  if (text.length <= MAX_LENGTH) return text;
  const head = text.slice(0, MAX_LENGTH);
  const end = Math.max(head.lastIndexOf('. '), head.lastIndexOf('。'));
  if (end > 0) return head.slice(0, end + 1);
  return `${head.slice(0, head.lastIndexOf(' ') > 0 ? head.lastIndexOf(' ') : MAX_LENGTH)}…`;
}

export function describe(markdown) {
  const body = markdown.replace(/^---\n[\s\S]*?\n---\n/, '');
  let inFence = false;
  const paragraphs = [];
  let current = [];
  for (const line of body.split('\n')) {
    if (/^(```|~~~)/.test(line)) inFence = !inFence;
    if (!inFence && line.trim() === '') {
      if (current.length > 0) paragraphs.push(current.join('\n'));
      current = [];
    } else {
      current.push(line);
    }
  }
  if (current.length > 0) paragraphs.push(current.join('\n'));
  const first = paragraphs.map((p) => p.trim()).find(isProse);
  return first ? shorten(plainText(first)) : '';
}

// Adds the description to the page's front matter, creating the front matter when the page has none. A page whose
// front matter already names a description keeps it.
export function withDescription(markdown) {
  const description = describe(markdown);
  if (!description) return markdown;
  // A JSON string is a valid YAML double-quoted scalar.
  const entry = `description: ${JSON.stringify(description)}`;
  const front = markdown.match(/^---\n([\s\S]*?)\n---\n/);
  if (!front) return `---\n${entry}\n---\n\n${markdown}`;
  if (/^description:/m.test(front[1])) return markdown;
  return `---\n${front[1]}\n${entry}\n---\n${markdown.slice(front[0].length)}`;
}
