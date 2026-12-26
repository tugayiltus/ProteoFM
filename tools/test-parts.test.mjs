// Proves that every test class lands in exactly one part, and that the check finds each kind of gap.
// Run by tools/test.sh parts.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { browserFaults, collectionsIn, faults, gateFaults, split } from './test-parts.mjs';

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
  const started = ['code', 'integration-1', 'integration-2', 'pages'];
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
  const step = (...parts) => '      - name: Install the browsers\n'
    + `        if: ${parts.map((part) => `matrix.part == '${part}'`).join(' || ')}\n        run: |\n`;
  assert.deepEqual(browserFaults(gate, step('pages', 'deployment'), scripts), []);
  for (const other of [step('pages'), step('pages', 'deployment', 'recovery'), '']) {
    assert.equal(browserFaults(gate, other, scripts).length, 1, other);
  }
  assert.equal(browserFaults('', '', scripts).length, 1);
});

test('the collection is read from the source', () => {
  const source = '[Collection(nameof(RunsAlone))]\npublic sealed class ATests(DatabaseFixture database)\n{\n}\n\n'
    + 'public sealed class BTests;\n'
    + '[Collection(nameof(SendsMail))]\n[Trait("Category", "Ldap")]\npublic sealed class CTests;';
  assert.deepEqual(collectionsIn(source), [['ATests', 'RunsAlone'], ['CTests', 'SendsMail']]);
});
