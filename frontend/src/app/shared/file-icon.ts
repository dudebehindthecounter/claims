import { DocumentDto } from '../core/api/api-types';

/** Material icon for a document's type. */
export function fileIcon(d: Pick<DocumentDto, 'contentType' | 'fileName'>): string {
  const type = (d.contentType ?? '').toLowerCase();
  const name = d.fileName.toLowerCase();
  if (type === 'application/pdf' || name.endsWith('.pdf')) return 'picture_as_pdf';
  if (type.startsWith('image/') || /\.(jpe?g|png)$/.test(name)) return 'image';
  return 'description';
}
