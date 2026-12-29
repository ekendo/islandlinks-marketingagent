import { definePreset } from '@primeuix/themes';
import Aura from '@primeuix/themes/aura';

export const marketingTheme = definePreset(Aura, {
  semantic: {
    primary: {
      50: '#eaf6f2', 100: '#d6ede4', 200: '#b2dbcc', 300: '#87c8b3',
      400: '#55ae93', 500: '#25866c', 600: '#19735b', 700: '#115f4b',
      800: '#0e4d3d', 900: '#0a3d30', 950: '#06271f'
    }
  }
});
