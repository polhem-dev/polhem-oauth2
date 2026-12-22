// Puts the "Copy page" control (components/OpenInLlm) above the table of contents. The two scroll together: the
// wrapper takes over the stickiness the table of contents has on its own (see styles.module.css).

import React from 'react';
import DocItemTOCDesktop from '@theme-original/DocItem/TOC/Desktop';
import OpenInLlm from '@site/src/components/OpenInLlm';
import styles from './styles.module.css';

export default function DocItemTOCDesktopWrapper(props) {
  return (
    <div className={styles.column}>
      <OpenInLlm alignEnd />
      <DocItemTOCDesktop {...props} />
    </div>
  );
}
