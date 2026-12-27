// domutils 4.1.0 fixes GHSA-42h4-gpjh-8xhf and five other advisories, and 2.x and 3.x have no fixed version. Version 4
// no longer exports `isTag`, which cheerio-select 2 and css-select 4 and 5 still call, so this package adds it back.
//
// It is a workspace of ../package.json named `domutils`, and the `overrides` there make cheerio, cheerio-select,
// css-select and htmlparser2 use it. A single top-level override of `domutils` does not work: npm rejects it as a
// conflict with the workspace, and a `file:` dependency in its place produces a lock file that `npm ci` cannot install.
//
// Remove this directory, the `workspaces` entry and those four overrides once `npm ls domutils` shows no 2.x or 3.x
// without them. That needs cheerio, cheerio-select and renderkid releases that depend on domutils 4, and Docusaurus,
// its search plugin and svgo to accept them or css-select 7.
export * from 'domutils-v4';
export { isTag } from 'domhandler';
