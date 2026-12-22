// The "Copy page" control: copies the page's markdown copy, opens it, or hands it to an AI chat.
//
// The markdown copy of every page is written next to its HTML by docusaurus-plugin-llms (docusaurus.config.js), at
// the page's own address with `.md` added, so the control needs nothing from the page but its address.

import React, { useEffect, useRef, useState } from 'react';
import clsx from 'clsx';
import Translate, { translate } from '@docusaurus/Translate';
import { useLocation } from '@docusaurus/router';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import styles from './styles.module.css';

function markdownPath(pathname) {
  return `${pathname.endsWith('/') ? pathname.slice(0, -1) : pathname}.md`;
}

function chatLinks(markdownUrl) {
  const prompt = translate(
    {
      id: 'theme.openInLlm.prompt',
      message: 'Read {url} and answer my questions about it.',
      description: 'The first message sent to an AI chat opened from a docs page',
    },
    { url: markdownUrl },
  );
  const q = encodeURIComponent(prompt);
  return [
    { id: 'chatgpt', href: `https://chatgpt.com/?q=${q}`, label: translate({ id: 'theme.openInLlm.chatgpt', message: 'Open in ChatGPT' }) },
    { id: 'claude', href: `https://claude.ai/new?q=${q}`, label: translate({ id: 'theme.openInLlm.claude', message: 'Open in Claude' }) },
  ];
}

function Icon({ d }) {
  return (
    <svg className={styles.icon} viewBox="0 0 24 24" aria-hidden="true">
      <path d={d} />
    </svg>
  );
}

const COPY = 'M8 8h11v11H8zM5 16V5h11';
const CHECK = 'M5 12l5 5L20 7';
const FILE = 'M14 3H6v18h12V7zM14 3v4h4M9 13h6M9 17h6';
const EXTERNAL = 'M14 4h6v6M20 4l-9 9M18 14v6H4V6h6';
const CHEVRON = 'M6 9l6 6 6-6';

// `alignEnd` opens the menu towards the left, for a control at the right edge of the window.
export default function OpenInLlm({ className, alignEnd = false }) {
  const { pathname } = useLocation();
  const { siteConfig } = useDocusaurusContext();
  const [open, setOpen] = useState(false);
  const [copied, setCopied] = useState(false);
  const root = useRef(null);

  const path = markdownPath(pathname);
  const markdownUrl = `${siteConfig.url}${path}`;

  useEffect(() => {
    if (!open) return undefined;
    const onPointer = (e) => {
      if (root.current && !root.current.contains(e.target)) setOpen(false);
    };
    const onKey = (e) => {
      if (e.key === 'Escape') setOpen(false);
    };
    document.addEventListener('mousedown', onPointer);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onPointer);
      document.removeEventListener('keydown', onKey);
    };
  }, [open]);

  useEffect(() => {
    setOpen(false);
    setCopied(false);
  }, [pathname]);

  const copy = async () => {
    setOpen(false);
    const text = fetch(path).then((response) => {
      if (!response.ok) throw new Error(`${response.status}`);
      return response.text();
    });
    // The failure is handled below, by whichever write was waiting for the text.
    text.catch(() => {});
    try {
      // Safari lets a page write to the clipboard only while the click is being handled, so the write starts now and
      // is given the text as a promise; writeText after the fetch would be refused there.
      if (typeof ClipboardItem !== 'undefined' && navigator.clipboard.write) {
        const blob = text.then((t) => new Blob([t], { type: 'text/plain' }));
        await navigator.clipboard.write([new ClipboardItem({ 'text/plain': blob })]);
      } else {
        await navigator.clipboard.writeText(await text);
      }
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } catch {
      // Without the clipboard (or the copy), the markdown opens instead, where it can be copied by hand.
      window.open(path, '_blank', 'noopener');
    }
  };

  return (
    <div ref={root} className={clsx(styles.root, className)}>
      <div className={styles.split}>
        <button type="button" className={styles.main} onClick={copy}>
          <Icon d={copied ? CHECK : COPY} />
          {copied ? (
            <Translate id="theme.openInLlm.copied">Copied</Translate>
          ) : (
            <Translate id="theme.openInLlm.copy">Copy page</Translate>
          )}
        </button>
        <button
          type="button"
          className={styles.toggle}
          aria-haspopup="menu"
          aria-expanded={open}
          aria-label={translate({ id: 'theme.openInLlm.more', message: 'More ways to use this page with AI' })}
          onClick={() => setOpen((v) => !v)}>
          <Icon d={CHEVRON} />
        </button>
      </div>
      {open && (
        <ul className={clsx(styles.menu, alignEnd && styles.menuEnd)} role="menu">
          <li role="none">
            <button type="button" role="menuitem" className={styles.item} onClick={copy}>
              <Icon d={COPY} />
              <span>
                <Translate id="theme.openInLlm.copy">Copy page</Translate>
                <small>
                  <Translate id="theme.openInLlm.copy.hint">As Markdown, for any AI</Translate>
                </small>
              </span>
            </button>
          </li>
          <li role="none">
            <a role="menuitem" className={styles.item} href={path} target="_blank" rel="noopener noreferrer">
              <Icon d={FILE} />
              <span>
                <Translate id="theme.openInLlm.view">View as Markdown</Translate>
                <small>
                  <Translate id="theme.openInLlm.view.hint">Opens the .md copy</Translate>
                </small>
              </span>
            </a>
          </li>
          {chatLinks(markdownUrl).map((link) => (
            <li role="none" key={link.id}>
              <a role="menuitem" className={styles.item} href={link.href} target="_blank" rel="noopener noreferrer">
                <Icon d={EXTERNAL} />
                <span>
                  {link.label}
                  <small>
                    <Translate id="theme.openInLlm.chat.hint">Ask about this page</Translate>
                  </small>
                </span>
              </a>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
