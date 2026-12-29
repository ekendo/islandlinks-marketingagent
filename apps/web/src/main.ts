import { provideZonelessChangeDetection } from "@angular/core";
import { bootstrapApplication } from '@angular/platform-browser';
import { providePrimeNG } from 'primeng/config';
import { App } from './app/app';
import { marketingTheme } from './app/theme';

bootstrapApplication(App, {
  providers: [provideZonelessChangeDetection(), providePrimeNG({ theme: { preset: marketingTheme, options: { darkModeSelector: false } } })]
}).catch(console.error);
