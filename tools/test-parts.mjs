#!/usr/bin/env node
// Splits the classes of the integration tests into parts, so that GitHub can run each part on its own machine. Playwright
// splits the browser tests by itself; only the number of their parts stands here.
// The classes come from the built assembly, so a new class lands in one part by itself. Starts no test.
// Usage: node tools/test-parts.mjs arguments <part>   The options that make `dotnet test` run one part, one on each line.
//        node tools/test-parts.mjs shard <part>       The option that makes Playwright run one part of the browser tests.
//        node tools/test-parts.mjs check              Fails when the parts do not hold every class exactly once, or when
//                                                     the workflow leaves out a part of tools/verify.sh or its browsers.
import { execFileSync } from 'node:child_process';
import { globSync, readFileSync } from 'node:fs';
import { basename, join } from 'node:path';
import { pathToFileURL } from 'node:url';

/** The matrix in the workflow names the same parts. `check` compares both. */
export const PARTS = 24;

/** The parts of the browser tests, `pages-1` and so on. */
export const PAGE_PARTS = 4;

const ROOT = join(import.meta.dirname, '..');
const PROJECT = 'tests/ProteoFM.IntegrationTests';
const WORKFLOW = '.github/workflows/verify.yml';
const GATE = 'tools/verify.sh';
const LIST_LIMIT = 64 * 1024 * 1024;
const USAGE_ERROR = 2;

const compare = (left, right) => (left < right ? -1 : Number(left > right));

/**
 * Gives each class to the part that has the fewest tests of the same collection. The classes of a named collection run
 * one after another, so every part needs its share of them. The same classes always give the same parts.
 */
export function split(classes, count = PARTS) {
  const parts = Array.from({ length: count }, () => []);
  const tests = (part, collection) =>
    part.filter((item) => collection === undefined || item.collection === collection).reduce((sum, item) => sum + item.tests, 0);
  const largestFirst = classes.toSorted((left, right) => right.tests - left.tests || compare(left.name, right.name));
  for (const item of largestFirst) {
    const [emptiest] = parts.toSorted(
      (left, right) => tests(left, item.collection) - tests(right, item.collection) || tests(left) - tests(right),
    );
    emptiest.push(item);
  }
  return parts;
}

const startedParts = (workflow) =>
  /^\s*part: \[([^\]]*)\]/m.exec(workflow)?.[1].split(',').map((entry) => entry.trim()) ?? [];

const withoutNumber = (part) => part.replace(/-\d+$/, '');

/** The workflow has to start every part that tools/verify.sh runs without arguments. */
export function gateFaults(gate, workflow) {
  const wanted = /\bthen parts=\(([^)]*)\)/.exec(gate)?.[1].split(' ') ?? [];
  if (wanted.length === 0) return ['tools/verify.sh names no parts'];
  const started = new Set(startedParts(workflow).map(withoutNumber));
  return wanted.filter((part) => !started.has(part)).map((part) => `the workflow does not start ${part}`);
}

/** Every numbered part of the browser tests has to run exactly once, or some of these tests never run. */
export function pageFaults(workflow, count = PAGE_PARTS) {
  const started = startedParts(workflow).filter((part) => withoutNumber(part) === 'pages').sort(compare).join(', ');
  const wanted = Array.from({ length: count }, (_, index) => `pages-${index + 1}`).sort(compare).join(', ');
  return started === wanted ? [] : [`the workflow starts [${started}] and not [${wanted}]`];
}

/** Whether a line of tools/verify.sh runs Playwright, by itself or through a script that it names. */
function opensBrowser(line, scripts) {
  return [...line.matchAll(/tools\/([\w-]+\.sh)(?: (\w+))?/g)].some(([, script, argument]) =>
    (script === 'test.sh' ? argument === 'browser' : /\bplaywright test\b/.test(scripts[script] ?? '')));
}

/** The workflow installs the browsers in the parts that open one, and only there. `scripts` holds each text by name. */
export function browserFaults(gate, workflow, scripts) {
  const blocks = [...gate.matchAll(/^if wants ([\w-]+); then\n([\s\S]*?)^fi$/gm)];
  const opening = new Set(blocks.filter(([, , lines]) => opensBrowser(lines, scripts)).map(([, part]) => part));
  const started = startedParts(workflow);
  const needed = started.filter((part) => opening.has(withoutNumber(part))).sort(compare);
  const condition = /- name: Install the browsers\n\s*if: (.*)\n/.exec(workflow)?.[1] ?? '';
  const names = [...condition.matchAll(/matrix\.part == '([\w-]+)'/g)].map(([, part]) => part);
  const prefixes = [...condition.matchAll(/startsWith\(matrix\.part, '([\w-]+)'\)/g)].map(([, prefix]) => prefix);
  const installed = started
    .filter((part) => names.includes(part) || prefixes.some((prefix) => part.startsWith(prefix))).sort(compare);
  if (needed.length > 0 && needed.join() === installed.join()) return [];
  return [`the workflow installs browsers for [${installed.join(', ')}] and not for [${needed.join(', ')}]`];
}

/** Everything that would leave out a class, run it twice or start a machine for nothing. */
export function faults(names, parts, workflow) {
  const found = [];
  const placed = parts.flatMap((part) => part.map((item) => item.name));
  for (const name of new Set([...names, ...placed])) {
    const times = placed.filter((other) => other === name).length;
    if (!names.includes(name)) found.push(`${name} is not in the assembly`);
    else if (times !== 1) found.push(`${name} is in ${times} parts`);
  }
  parts.forEach((part, index) => {
    if (part.length === 0) found.push(`part ${index + 1} is empty`);
  });
  const started = startedParts(workflow).filter((entry) => entry.startsWith('integration')).sort(compare).join(', ');
  const wanted = parts.map((_, index) => `integration-${index + 1}`).sort(compare).join(', ');
  if (started !== wanted) found.push(`the workflow starts [${started}] and not [${wanted}]`);
  return found;
}

/** Reads the collection of each class from its source. It only evens out the parts: no class gets lost without it. */
export function collectionsIn(source) {
  const attributes = /\[Collection\(nameof\((\w+)\)\)\]\s*(?:\[[^\n]*\]\s*)*public (?:sealed )?class (\w+)/g;
  return [...source.matchAll(attributes)].map(([, collection, name]) => [name, collection]);
}

function list(option) {
  const assembly = join(PROJECT, 'bin', process.env.CONFIGURATION ?? 'Release', 'net10.0', 'ProteoFM.IntegrationTests.dll');
  const output = execFileSync('dotnet', [assembly, '-noLogo', '-preEnumerateTheories', '-list', `${option}/json`], {
    cwd: ROOT, encoding: 'utf8', maxBuffer: LIST_LIMIT,
  });
  return JSON.parse(output);
}

function readClasses() {
  const collections = new Map(
    globSync(`${PROJECT}/*.cs`, { cwd: ROOT }).flatMap((file) => collectionsIn(readFileSync(join(ROOT, file), 'utf8'))),
  );
  const tests = Map.groupBy(list('full'), (test) => test.Class);
  return [...tests].map(([name, cases]) => ({
    name, tests: cases.length, collection: collections.get(name.split('.').at(-1)) ?? '',
  }));
}

function printArguments(part) {
  const classes = split(readClasses())[part - 1];
  const tests = classes.reduce((sum, item) => sum + item.tests, 0);
  // Without this number a filter that matches nothing would only make the part shorter.
  console.log(['--minimum-expected-tests', tests, ...classes.flatMap((item) => ['--filter-class', item.name])].join('\n'));
}

function check() {
  const parts = split(readClasses());
  // A second list, so that a class that `readClasses` loses is found too.
  const names = list('classes');
  parts.forEach((part, index) => {
    const tests = Map.groupBy(part, (item) => item.collection || 'at the same time');
    const sums = [...tests].sort(([left], [right]) => compare(left, right))
      .map(([collection, items]) => `${items.reduce((sum, item) => sum + item.tests, 0)} ${collection}`);
    console.log(`integration-${index + 1}: ${part.length} classes, tests: ${sums.join(', ')}`);
  });
  const read = (file) => readFileSync(join(ROOT, file), 'utf8');
  const workflow = read(WORKFLOW);
  const scripts = Object.fromEntries(globSync('tools/*.sh', { cwd: ROOT }).map((file) => [basename(file), read(file)]));
  const gate = read(GATE);
  const found = [
    ...faults(names, parts, workflow), ...gateFaults(gate, workflow), ...pageFaults(workflow),
    ...browserFaults(gate, workflow, scripts),
  ];
  for (const fault of found) console.error(fault);
  console.log(`Test parts: ${names.length} classes, ${parts.length} parts, ${found.length} faults.`);
  process.exitCode = found.length === 0 ? 0 : 1;
}

function main([command, part]) {
  if (command === 'check' && part === undefined) return check();
  const known = (count) => Array.from({ length: count }, (_, index) => `${index + 1}`).includes(part);
  if (command === 'arguments' && known(PARTS)) return printArguments(Number(part));
  if (command === 'shard' && known(PAGE_PARTS)) return console.log(`--shard=${part}/${PAGE_PARTS}`);
  console.error(`Usage: node tools/test-parts.mjs check | arguments <1-${PARTS}> | shard <1-${PAGE_PARTS}>`);
  process.exitCode = USAGE_ERROR;
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) main(process.argv.slice(2));
