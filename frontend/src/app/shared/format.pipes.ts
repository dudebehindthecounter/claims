import { Pipe, PipeTransform } from '@angular/core';
import { ageLabel, fileSize, relativeTime } from './format';

/** Whole-day age: "Today", "1 day", "3 days". */
@Pipe({ name: 'age' })
export class AgePipe implements PipeTransform {
  transform(days: number | null | undefined): string {
    return ageLabel(days);
  }
}

/** Relative time from now ("3 hours ago"); pure, so it is computed at render time. */
@Pipe({ name: 'relativeTime' })
export class RelativeTimePipe implements PipeTransform {
  transform(iso: string | null | undefined): string {
    return relativeTime(iso);
  }
}

@Pipe({ name: 'fileSize' })
export class FileSizePipe implements PipeTransform {
  transform(bytes: number | null | undefined): string {
    return fileSize(bytes);
  }
}
