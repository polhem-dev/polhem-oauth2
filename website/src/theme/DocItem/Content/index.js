// A page without a table of contents (no headings, or `hide_table_of_contents`) has no place for the "Copy page"
// control (components/OpenInLlm) beside or above it, so the control goes above the content instead. The condition is
// the one under which DocItem/Layout leaves the table of contents out.

import React from 'react';
import { useDoc } from '@docusaurus/plugin-content-docs/client';
import DocItemContent from '@theme-original/DocItem/Content';
import OpenInLlm from '@site/src/components/OpenInLlm';

export default function DocItemContentWrapper(props) {
  const { toc, frontMatter } = useDoc();
  const hasToc = !frontMatter.hide_table_of_contents && toc.length > 0;
  return (
    <>
      {!hasToc && <OpenInLlm />}
      <DocItemContent {...props} />
    </>
  );
}
