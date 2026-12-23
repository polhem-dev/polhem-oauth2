// The API reference exists in English only (see docusaurus.config.js). Choosing another language on an API page leads to
// that locale's address of the page, which no build has; GitHub Pages answers it with the English site's 404 page, and
// this sends the reader on to the English page instead.
import siteConfig from '@generated/docusaurus.config';

const { baseUrl, i18n } = siteConfig;
const otherLocales = i18n.locales.filter((locale) => locale !== i18n.defaultLocale);

export function onRouteDidUpdate({ location }) {
  for (const locale of otherLocales) {
    const prefix = `${baseUrl}${locale}/api`;
    const rest = location.pathname.slice(prefix.length);
    if (location.pathname.startsWith(prefix) && (rest === '' || rest.startsWith('/'))) {
      window.location.replace(`${baseUrl}api${rest}${location.search}${location.hash}`);
      return;
    }
  }
}
