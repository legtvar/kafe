import { HRIB } from '../../schemas/generic';

export function entriesMapper(entries: any) {
    const entriesTyped = entries as { id: HRIB; propertyName?: string }[];

    if (!entriesTyped) return undefined;

    return entriesTyped.map((entry) => ({
        artifactId: entry.id,
        propertyName: entry.propertyName ?? 'Film',
    }));
}
