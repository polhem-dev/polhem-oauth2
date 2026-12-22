// On a narrow window the table of contents collapses above the content; the "Copy page" control
// (components/OpenInLlm) goes above it. Docusaurus renders this table of contents on a wide window too and hides it
// with CSS, so the control is hidden the same way; the desktop table of contents has its own.

import React from 'react';
import DocItemTOCMobile from '@theme-original/DocItem/TOC/Mobile';
import OpenInLlm from '@site/src/components/OpenInLlm';
import styles from './styles.module.css';

export default function DocItemTOCMobileWrapper(props) {
  return (
    <>
      <OpenInLlm className={styles.mobileOnly} />
      <DocItemTOCMobile {...props} />
    </>
  );
}
