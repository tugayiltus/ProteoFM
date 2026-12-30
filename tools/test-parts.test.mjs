// Proves that every test class lands in exactly one part, and that the check finds each kind of gap.
// Run by tools/test.sh parts.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { browserFaults, collectionsIn, faults, gateFaults, pageFaults, split } from './test-parts.mjs';

const COLLECTIONS = ['', '', 'RunsAlone', 'SendsMail'];
const classes = Array.from({ length: 40 }, (_, index) => ({
  name: `Sample${index}Tests`, tests: 1 + ((index * 7) % 23), collection: COLLECTIONS[index % COLLECTIONS.length],
}));
const names = classes.map((item) => item.name);
const LARGEST = 23;
const workflow = (...parts) => `      matrix:\n        part: [${parts.join(', ')}]\n    runs-on: ubuntu-24.04\n`;
const complete = workflow('code', 'integration-1', 'integration-2', 'integration-3', 'pages');

test('every class is in exactly one part', () => {
  const parts = split(classes, 3);
  assert.deepEqual(parts.flat().map((item) => item.name).sort(), names.toSorted());
  assert.deepEqual(faults(names, parts, complete), []);
});

test('a new class lands in a part by itself', () => {
  const parts = split([...classes, { name: 'NewTests', tests: 5, collection: '' }], 3);
  assert.equal(parts.flat().filter((item) => item.name === 'NewTests').length, 1);
});

test('the order of the list does not change the parts', () => {
  assert.deepEqual(split(classes.toReversed(), 3), split(classes, 3));
});

test('each part gets its share of every collection', () => {
  for (const collection of new Set(COLLECTIONS)) {
    const sums = split(classes, 3).map((part) =>
      part.filter((item) => item.collection === collection).reduce((sum, item) => sum + item.tests, 0));
    assert.ok(Math.max(...sums) - Math.min(...sums) <= LARGEST, `${collection}: ${sums.join(', ')}`);
  }
});

test('a class that is missing, doubled or unknown is a fault', () => {
  const parts = split(classes, 3);
  assert.deepEqual(faults([...names, 'LostTests'], parts, complete), ['LostTests is in 0 parts']);
  const [first] = parts[0];
  const doubled = [parts[0], [...parts[1], first], parts[2]];
  assert.deepEqual(faults(names, doubled, complete), [`${first.name} is in 2 parts`]);
  const others = names.filter((name) => name !== first.name);
  assert.deepEqual(faults(others, parts, complete), [`${first.name} is not in the assembly`]);
});

test('an empty part is a fault', () => {
  const parts = split([{ name: 'ATests', tests: 1, collection: '' }], 2);
  assert.deepEqual(faults(['ATests'], parts, workflow('integration-1', 'integration-2')), ['part 2 is empty']);
});

test('a workflow that starts other parts is a fault', () => {
  const parts = split(classes, 3);
  for (const other of [
    '', workflow('code'), workflow('integration-1', 'integration-2'),
    workflow('integration-1', 'integration-2', 'integration-2', 'integration-3'),
    workflow('integration-1', 'integration-2', 'integration-3', 'integration-4'),
  ]) {
    assert.equal(faults(names, parts, other).length, 1, other);
  }
});

test('a part of the gate that the workflow does not start is a fault', () => {
  const gate = 'if ((${#parts[@]} == 0)); then parts=(code integration pages clean-install); fi\n';
  const started = ['code', 'integration-1', 'integration-2', 'pages-1'];
  assert.deepEqual(gateFaults(gate, workflow(...started, 'clean-install')), []);
  assert.deepEqual(gateFaults(gate, workflow(...started)), ['the workflow does not start clean-install']);
  assert.deepEqual(gateFaults('', workflow(...started)), ['tools/verify.sh names no parts']);
});

test('browsers in other parts than those that open one are a fault', () => {
  const gate = 'if wants pages; then\n  run_together browser "tools/test.sh browser"\nfi\n'
    + 'if wants deployment; then\n  run_together deployment "env SKIP_BUILD=0 tools/test-deployment.sh"\nfi\n'
    + 'if wants recovery; then\n  if wants deployment; then ready=1; else ready=0; fi\n'
    + '  run_together recovery "tools/test-recovery.sh"\nfi\n';
  const scripts = { 'test-deployment.sh': 'npm exec -- playwright test --config live', 'test-recovery.sh': 'curl' };
  const started = workflow('code', 'web', 'pages-1', 'pages-2', 'deployment', 'recovery');
  const step = (condition) => `${started}      - name: Install the browsers\n        if: ${condition}\n        run: |\n`;
  const pages = "startsWith(matrix.part, 'pages-')";
  const deployment = "matrix.part == 'deployment'";
  assert.deepEqual(browserFaults(gate, step(`${pages} || ${deployment}`), scripts), []);
  const others = [
    pages, `${pages} || ${deployment} || matrix.part == 'recovery'`,
    // The parts have numbers, so this one starts without a browser.
    `matrix.part == 'pages' || ${deployment}`, `matrix.part == 'pages-1' || ${deployment}`,
  ];
  for (const other of others) assert.equal(browserFaults(gate, step(other), scripts).length, 1, other);
  assert.equal(browserFaults(gate, started, scripts).length, 1);
  assert.equal(browserFaults('', '', scripts).length, 1);
});

test('a part of the browser tests that is missing, too much or without a number is a fault', () => {
  assert.deepEqual(pageFaults(workflow('code', 'pages-2', 'pages-1'), 2), []);
  for (const parts of [['code'], ['pages'], ['pages-1'], ['pages-1', 'pages-1'], ['pages-1', 'pages-2', 'pages-3']]) {
    assert.equal(pageFaults(workflow(...parts), 2).length, 1, parts.join());
  }
});

test('the collection is read from the source', () => {
  const source = '[Collection(nameof(RunsAlone))]\npublic sealed class ATests(DatabaseFixture database)\n{\n}\n\n'
    + 'public sealed class BTests;\n'
    + '[Collection(nameof(SendsMail))]\n[Trait("Category", "Ldap")]\npublic sealed class CTests;';
  assert.deepEqual(collectionsIn(source), [['ATests', 'RunsAlone'], ['CTests', 'SendsMail']]);
});
