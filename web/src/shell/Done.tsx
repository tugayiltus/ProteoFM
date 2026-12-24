import { Banner } from '@astryxdesign/core/Banner';

/** Tells that something has worked. */
export const Done = ({ text }: { text: string }) => <Banner role="status" status="success" container="card" title={text} />;
