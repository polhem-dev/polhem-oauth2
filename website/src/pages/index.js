import Link from '@docusaurus/Link';
import Translate, { translate } from '@docusaurus/Translate';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import CodeBlock from '@theme/CodeBlock';
import Heading from '@theme/Heading';
import Layout from '@theme/Layout';
import home from '@site/generated/home.json';
import styles from './index.module.css';

// The package an application of each kind installs. The cards themselves come from the documentation index. A document
// mapped to `null` gets no card, and one that is missing here fails the build, so a new guide needs a decision.
const packages = {
  'guides/desktop': 'Polhem.OAuth2',
  'guides/maui': 'Polhem.OAuth2',
  'guides/browser': 'Polhem.OAuth2.Wasm',
  'guides/aspnetcore': 'Polhem.OAuth2.AspNetCore',
  'guides/aspnet-system-web': 'Polhem.OAuth2.AspNet',
  'guides/device-flow': 'Polhem.OAuth2',
  'guides/other-server-frameworks': null,
  'guides/separate-back-end': 'Polhem.OAuth2.AspNetCore',
};

function packageOf(id) {
  if (!(id in packages)) throw new Error(`src/pages/index.js: name the package of ${id}, or null for no card.`);
  return packages[id];
}

// The page lists the documents of the latest release. Those of main are checked as well, so that a new guide fails the
// pull request that adds it, not the deployment after its release.
home.current.en.applications.forEach(({ id }) => packageOf(id));

export default function Home() {
  const { i18n } = useDocusaurusContext();
  const { applications, accounts } = home.shown[i18n.currentLocale];
  return (
    <Layout
      description={translate({
        id: 'home.description',
        message: 'Sign in with OAuth2 and OpenID Connect from desktop, .NET MAUI, browser and ASP.NET applications.',
      })}>
      <header className={styles.hero}>
        <Heading as="h1">
          <Translate id="home.title">One API to sign in from every kind of .NET application</Translate>
        </Heading>
        <p className={styles.tagline}>
          <Translate id="home.description">
            Sign in with OAuth2 and OpenID Connect from desktop, .NET MAUI, browser and ASP.NET applications.
          </Translate>
        </p>
        <CodeBlock language="text" className={styles.install}>
          dotnet add package Polhem.OAuth2
        </CodeBlock>
        <div className={styles.buttons}>
          <Link className="button button--primary button--lg" to="/docs">
            <Translate id="home.button.docs">Read the docs</Translate>
          </Link>
          <Link className="button button--outline button--secondary button--lg" to="/docs/guides/samples">
            <Translate id="home.button.samples">See the samples</Translate>
          </Link>
        </div>
      </header>
      <main className={styles.main}>
        <Heading as="h2">
          <Translate id="home.applications">What kind of application are you building?</Translate>
        </Heading>
        <div className={styles.cards}>
          {applications
            .filter(({ id }) => packageOf(id) !== null)
            .map(({ id, title, text }) => (
              <Link key={id} className={styles.card} to={`/docs/${id}`}>
                <Heading as="h3">{title}</Heading>
                <p>{text}</p>
                <code>{packageOf(id)}</code>
              </Link>
            ))}
        </div>
        <Heading as="h2">
          <Translate id="home.accounts">Which accounts do your users sign in with?</Translate>
        </Heading>
        <ul className={styles.accounts}>
          {accounts.map(({ id, title }) => (
            <li key={id}>
              <Link to={`/docs/${id}`}>{title}</Link>
            </li>
          ))}
        </ul>
      </main>
    </Layout>
  );
}
