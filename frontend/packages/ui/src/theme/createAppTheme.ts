import { createElement, type CSSProperties } from 'react';
import {
  createTheme,
  type CSSProperties as MuiCSSProperties,
  type Shadows,
  type Theme,
  type ThemeOptions,
} from '@mui/material/styles';
import { alertClasses } from '@mui/material/Alert';
import { alertTitleClasses } from '@mui/material/AlertTitle';
import { outlinedInputClasses } from '@mui/material/OutlinedInput';
import { switchClasses } from '@mui/material/Switch';
import { tableBodyClasses } from '@mui/material/TableBody';
import { tabClasses } from '@mui/material/Tab';
import { toggleButtonClasses } from '@mui/material/ToggleButton';
import { deriveBrand, type DerivedColors } from '@ncodegroup/identity-brand/derive';
import instrument from '@ncodegroup/identity-brand/instrument.json';
import type { BrandingConfig } from '@ncodegroup/identity-config';
import {
  CONTROL_FACE,
  CONTROL_MARK,
  CheckboxCheckedIcon,
  CheckboxIcon,
  CheckboxIndeterminateIcon,
  RadioCheckedIcon,
  RadioIcon,
} from './controlIcons.js';

/** A theme's color mode. */
export type ColorMode = 'light' | 'dark';

/** Every Instrument color role by its token name, as "#RRGGBB" or an `rgb()` value. */
export type InstrumentColors = Readonly<
  Record<keyof (typeof instrument)['palette']['light']['instrument'], string>
>;

/** The numbers Instrument measures a layout in, by name, in pixels. */
export type InstrumentMeasures = {
  /** The corner radii. */
  readonly radius: Readonly<Record<keyof (typeof instrument)['radius'], number>>;
  /** The spacing scale. */
  readonly space: Readonly<Record<keyof (typeof instrument)['space'], number>>;
  /** The control heights and the other fixed sizes. */
  readonly size: Readonly<Record<keyof (typeof instrument)['size'], number>>;
  /** The focus ring's width and its offset from the element. */
  readonly focus: { readonly width: number; readonly offset: number };
};

/** What the reader's browser says, which the theme cannot read from the branding. */
export type AppThemeOptions = {
  /** The reader's system color mode, used when the branding names none. */
  readonly systemMode?: ColorMode;
  /** Whether the reader asks for reduced motion; every transition is then instant. */
  readonly reducedMotion?: boolean;
};

// Material UI's theme types grow by declaration merging, which only an interface takes.
declare module '@mui/material/styles' {
  interface Palette {
    instrument: InstrumentColors;
  }
  interface PaletteOptions {
    instrument?: InstrumentColors;
  }
  interface TypographyVariants {
    fontFamilyMono: string;
    label: CSSProperties;
    field: CSSProperties;
    value: CSSProperties;
    code: CSSProperties;
    readout: CSSProperties;
  }
  interface TypographyVariantsOptions {
    fontFamilyMono?: string;
    label?: CSSProperties;
    field?: CSSProperties;
    value?: CSSProperties;
    code?: CSSProperties;
    readout?: CSSProperties;
  }
  interface Theme {
    instrument: InstrumentMeasures;
  }
  interface ThemeOptions {
    instrument?: InstrumentMeasures;
  }
}

declare module '@mui/material/Typography' {
  interface TypographyPropsVariantOverrides {
    label: true;
    field: true;
    value: true;
    code: true;
    readout: true;
  }
}

type VariantData =
  (typeof instrument)['typography']['variants'][keyof (typeof instrument)['typography']['variants']];

function style(variant: VariantData): MuiCSSProperties {
  const values: Record<string, string | number> = { ...variant };
  delete values.role;
  return values as MuiCSSProperties;
}

const { variants } = instrument.typography;

const TYPOGRAPHY: ThemeOptions['typography'] = {
  fontFamily: instrument.typography.fontFamily,
  fontFamilyMono: instrument.typography.fontFamilyMono,
  fontSize: instrument.typography.fontSize,
  fontWeightRegular: instrument.typography.fontWeightRegular,
  fontWeightMedium: instrument.typography.fontWeightMedium,
  fontWeightBold: instrument.typography.fontWeightBold,
  h1: style(variants.h1),
  h2: style(variants.h2),
  h3: style(variants.h3),
  h4: style(variants.h4),
  h5: style(variants.h5),
  h6: style(variants.h6),
  subtitle1: style(variants.subtitle1),
  subtitle2: style(variants.subtitle2),
  body1: style(variants.body1),
  body2: style(variants.body2),
  button: style(variants.button),
  overline: style(variants.overline),
  label: style(variants.label),
  field: style(variants.field),
  value: style(variants.value),
  code: style(variants.code),
  readout: style(variants.readout),
};

// Instrument names the widest width of the smaller layout; Material UI names where the larger one starts.
const BREAKPOINTS = {
  values: {
    xs: 0,
    sm: instrument.breakpoints.phone + 1,
    md: instrument.breakpoints.tablet + 1,
    lg: instrument.breakpoints.desk + 1,
    // Instrument names no wider layout than lg, so xl keeps Material UI's own value.
    xl: 1536,
  },
};

// The media query Material UI writes for breakpoints.down('sm'): a phone, Instrument's narrowest layout.
const PHONE = `@media (max-width:${String(instrument.breakpoints.phone)}.95px)`;

// Material UI's severities and the Instrument role each one takes.
const ALERTS = [
  ['success', 'success'],
  ['info', 'info'],
  ['warning', 'warning'],
  ['error', 'danger'],
] as const;

// The width of an alert's signal bar, in pixels.
const SIGNAL_BAR = 5;

// The width of a caution's hazard bar, in pixels.
const HAZARD_BAR = 9;

// The gap between an alert's bar and its text, in pixels.
const BAR_GAP = 13;

// The width of a bold line, a current tab's, a latched key's and a chosen radio's ring, in pixels: NCode Brand's
// border-bold, which mui/instrument.json does not carry until NCode Brand exports it
// (https://github.com/NCodeGroup/brand/issues/97).
const BORDER_BOLD = 2;

// The width of a check box's tick and bar, in pixels, as NCode Brand's base.css draws a checked box's tick.
const TICK = 2;

// The weight of a selector's current entry: NCode Brand's weight-semibold, which mui/instrument.json carries only
// inside its type roles.
const SEMIBOLD = 600;

const MEASURES: InstrumentMeasures = {
  radius: instrument.radius,
  space: instrument.space,
  size: instrument.size,
  focus: instrument.focus,
};

function paletteOf(
  mode: ColorMode,
  derived: DerivedColors,
  colors: InstrumentColors,
): ThemeOptions['palette'] {
  const base = instrument.palette[mode];
  return {
    mode,
    primary: {
      main: derived.primary,
      dark: derived['primary-hover'],
      contrastText: derived['on-primary'],
    },
    // The neutral text, the same in both modes, which no tenant's color drives (guidelines/12-applying.md).
    secondary: base.secondary,
    error: base.error,
    warning: base.warning,
    info: base.info,
    success: base.success,
    background: base.background,
    text: base.text,
    divider: base.divider,
    action: { disabled: colors['text-disabled'], disabledBackground: colors['surface-sunken'] },
    instrument: colors,
  };
}

function transitionsOf(reducedMotion: boolean): ThemeOptions['transitions'] {
  const { duration, easing } = instrument.transitions;
  const still = reducedMotion ? 0 : undefined;
  return {
    duration: {
      shortest: still ?? duration.quick,
      shorter: still ?? duration.quick,
      short: still ?? duration.quick,
      standard: still ?? duration.move,
      complex: still ?? duration.enter,
      enteringScreen: still ?? duration.enter,
      leavingScreen: still ?? duration.move,
    },
    easing: { easeOut: easing.out, easeInOut: easing['in-out'] },
    ...(reducedMotion ? { create: () => 'none' } : {}),
  };
}

/**
 * A key's hairline edge, drawn as an inset ring so the key keeps its size, at rest, touched, focused and pressed.
 */
function edged(edge: string): MuiCSSProperties {
  const ring = `inset 0 0 0 1px ${edge}`;
  return {
    boxShadow: ring,
    '&:hover': { boxShadow: ring },
    '&.Mui-focusVisible': { boxShadow: ring },
    '&:active': { boxShadow: ring },
  };
}

function componentsOf(
  mode: ColorMode,
  colors: InstrumentColors,
  reducedMotion: boolean,
): ThemeOptions['components'] {
  const { radius } = instrument;
  const { duration, easing } = instrument.transitions;
  // The one soft shadow, under a menu, a sheet, a dialog or a tooltip: the mode's highest elevation.
  const overlay = instrument.shadows[mode][24] ?? 'none';
  const ring = {
    outline: `${String(instrument.focus.width)}px solid ${colors.focus}`,
    outlineOffset: `${String(instrument.focus.offset)}px`,
  };
  return {
    MuiCssBaseline: {
      styleOverrides: {
        // A text field shows its focus by its outline, so its input takes no ring of its own.
        ':focus-visible:not(.MuiInputBase-input)': ring,
        // A reader who asks for reduced motion sees none, as NCode Brand's base.css does.
        ...(reducedMotion
          ? {
              '*, *::before, *::after': {
                animation: 'none !important',
                transition: 'none !important',
                scrollBehavior: 'auto !important',
              },
            }
          : {}),
      },
    },
    MuiButtonBase: {
      defaultProps: { disableRipple: true },
      styleOverrides: { root: { '&.Mui-focusVisible': ring } },
    },
    // A field's label stands above its well in sentence case, never inside it, as NCode Brand's base.css sets
    // .field__label.
    MuiInputLabel: {
      defaultProps: { shrink: true },
      styleOverrides: {
        root: {
          ...style(instrument.typography.variants.field),
          color: colors.text,
          '&.Mui-focused': { color: colors.text },
          '&.Mui-error': { color: colors['danger-text'] },
          '&.Mui-disabled': { color: colors['text-disabled'] },
          variants: [
            {
              props: { variant: 'outlined' },
              style: {
                position: 'static',
                transform: 'none',
                maxWidth: '100%',
                marginBottom: '0.375rem',
              },
            },
          ],
        },
      },
    },
    MuiOutlinedInput: {
      styleOverrides: {
        root: {
          [`&.Mui-focused:not(.Mui-error) .${outlinedInputClasses.notchedOutline}`]: {
            borderColor: colors.focus,
            borderWidth: instrument.focus.width,
          },
          // A well is flat: its face on an edge of border-strong, 3 to 1 against every surface, danger-mark in error.
          backgroundColor: colors.well,
          [`& .${outlinedInputClasses.notchedOutline}`]: { borderColor: colors['border-strong'] },
          // The label stands above the well, so its outline cuts no notch for it, whatever notched says.
          [`& .${outlinedInputClasses.notchedOutline} legend`]: { maxWidth: '0.01px' },
          [`&:hover:not(.Mui-disabled):not(.Mui-focused):not(.Mui-error) .${outlinedInputClasses.notchedOutline}`]:
            { borderColor: colors['text-secondary'] },
          [`&.Mui-error .${outlinedInputClasses.notchedOutline}`]: {
            borderColor: colors['danger-mark'],
          },
          '&.Mui-disabled': { backgroundColor: colors['surface-sunken'] },
          [`&.Mui-disabled .${outlinedInputClasses.notchedOutline}`]: {
            borderColor: colors.border,
          },
        },
      },
    },
    // A check box and a radio are a face of well on an edge of border-strong; a checked box is primary on primary-edge
    // with an on-primary tick, and a chosen radio rings and dots its face in primary-text.
    MuiCheckbox: {
      defaultProps: {
        icon: createElement(CheckboxIcon),
        checkedIcon: createElement(CheckboxCheckedIcon),
        indeterminateIcon: createElement(CheckboxIndeterminateIcon),
      },
      styleOverrides: {
        root: {
          [`& .${CONTROL_FACE}`]: { fill: colors.well, stroke: colors['border-strong'] },
          [`& .${CONTROL_MARK}`]: {
            fill: 'none',
            stroke: colors['on-primary'],
            strokeWidth: TICK,
            strokeLinecap: 'round',
            strokeLinejoin: 'round',
          },
          [`&.Mui-checked .${CONTROL_FACE}, &.MuiCheckbox-indeterminate .${CONTROL_FACE}`]: {
            fill: colors.primary,
            stroke: colors['primary-edge'],
          },
          [`&.Mui-disabled .${CONTROL_FACE}`]: {
            fill: colors['surface-sunken'],
            stroke: colors.border,
          },
          [`&.Mui-disabled .${CONTROL_MARK}`]: { stroke: colors['text-disabled'] },
        },
      },
    },
    MuiRadio: {
      defaultProps: {
        icon: createElement(RadioIcon),
        checkedIcon: createElement(RadioCheckedIcon),
      },
      styleOverrides: {
        root: {
          [`& .${CONTROL_FACE}`]: { fill: colors.well, stroke: colors['border-strong'] },
          [`&.Mui-checked .${CONTROL_FACE}`]: {
            stroke: colors['primary-text'],
            strokeWidth: BORDER_BOLD,
          },
          [`& .${CONTROL_MARK}`]: { fill: colors['primary-text'] },
          [`&.Mui-disabled .${CONTROL_FACE}`]: {
            fill: colors['surface-sunken'],
            stroke: colors.border,
          },
          [`&.Mui-disabled .${CONTROL_MARK}`]: { fill: colors['text-disabled'] },
        },
      },
    },
    // A switch's track is a well on an edge of border-strong, and primary on primary-edge when the switch is on.
    MuiSwitch: {
      styleOverrides: {
        track: {
          opacity: 1,
          boxSizing: 'border-box',
          backgroundColor: colors.well,
          border: `1px solid ${colors['border-strong']}`,
        },
        thumb: { boxShadow: 'none', backgroundColor: colors['border-strong'] },
        switchBase: {
          [`&.${switchClasses.checked} + .${switchClasses.track}`]: {
            opacity: 1,
            backgroundColor: colors.primary,
            borderColor: colors['primary-edge'],
          },
          [`&.${switchClasses.checked} .${switchClasses.thumb}`]: {
            backgroundColor: colors['on-primary'],
          },
          [`&.${switchClasses.disabled} + .${switchClasses.track}`]: {
            opacity: 1,
            backgroundColor: colors['surface-sunken'],
            borderColor: colors.border,
          },
          [`&.${switchClasses.disabled} .${switchClasses.thumb}`]: {
            backgroundColor: colors['text-disabled'],
          },
        },
      },
    },
    MuiIconButton: {
      styleOverrides: {
        root: {
          borderRadius: radius.control,
          '&:hover': { backgroundColor: colors['ghost-hover'] },
          '&:active': { backgroundColor: colors['ghost-pressed'] },
        },
      },
    },
    // A toggle key is a key on the control face; latched, it is primary-text on primary-subtle over a line at its foot.
    MuiToggleButton: {
      styleOverrides: {
        root: {
          color: colors.text,
          backgroundColor: colors.control,
          borderColor: colors['border-strong'],
          '&:hover': { backgroundColor: colors['control-hover'] },
          [`&.${toggleButtonClasses.selected}, &.${toggleButtonClasses.selected}:hover`]: {
            color: colors['primary-text'],
            backgroundColor: colors['primary-subtle'],
            boxShadow: `inset 0 -${String(BORDER_BOLD)}px 0 ${colors['primary-text']}`,
          },
        },
      },
    },
    // The current entry of a selector, a tab, is primary-text at weight 600 over a line of primary-text, with no fill.
    MuiTabs: {
      styleOverrides: {
        indicator: { height: BORDER_BOLD, backgroundColor: colors['primary-text'] },
      },
    },
    MuiTab: {
      styleOverrides: {
        root: {
          color: colors['text-secondary'],
          [`&.${tabClasses.selected}`]: { color: colors['primary-text'], fontWeight: SEMIBOLD },
        },
      },
    },
    // The brand as text is primary-text, which holds 4.5 to 1 on the page; primary is a key's face.
    MuiLink: {
      styleOverrides: {
        root: {
          variants: [{ props: { color: 'primary' }, style: { color: colors['primary-text'] } }],
        },
      },
    },
    MuiButton: {
      defaultProps: { disableElevation: true },
      styleOverrides: {
        root: {
          borderRadius: radius.control,
          transition: `background-color ${String(duration.quick)}ms ${easing.out}, border-color ${String(duration.quick)}ms ${easing.out}`,
          '&.Mui-disabled': { boxShadow: 'none' },
          // A key is a hairline edge and a face whose fill steps when touched and when pressed, and it keeps its place;
          // a ghost key, the text variant, has no face until it is touched.
          variants: [
            // A disabled key is sunken and unlit, on a hairline edge.
            {
              props: { variant: 'contained' },
              style: {
                ...edged(colors['border-strong']),
                '&.Mui-disabled': { boxShadow: `inset 0 0 0 1px ${colors.border}` },
              },
            },
            {
              props: { variant: 'contained', color: 'primary' },
              style: {
                ...edged(colors['primary-edge']),
                '&:active': {
                  boxShadow: `inset 0 0 0 1px ${colors['primary-edge']}`,
                  backgroundColor: colors['primary-pressed'],
                },
              },
            },
            {
              props: { variant: 'contained', color: 'error' },
              style: {
                ...edged(colors['danger-hover']),
                '&:active': {
                  boxShadow: `inset 0 0 0 1px ${colors['danger-hover']}`,
                  backgroundColor: colors['danger-hover'],
                },
              },
            },
            {
              props: { variant: 'outlined' },
              style: {
                backgroundColor: colors.control,
                borderColor: colors['border-strong'],
                '&:hover': { backgroundColor: colors['control-hover'] },
                '&:active': { backgroundColor: colors['control-pressed'] },
                '&.Mui-disabled': {
                  backgroundColor: colors['surface-sunken'],
                  borderColor: colors.border,
                },
              },
            },
            {
              props: { variant: 'text' },
              style: {
                '&:hover': { backgroundColor: colors['ghost-hover'] },
                '&:active': { backgroundColor: colors['ghost-pressed'] },
              },
            },
            // A key whose ink is primary-text is tinted with primary-subtle when touched: deriveBrand holds
            // primary-text at 4.5 to 1 on it, and not on a ghost face over the page or on a pressed control face.
            {
              props: { variant: 'text', color: 'primary' },
              style: {
                color: colors['primary-text'],
                '&:hover': { backgroundColor: colors['primary-subtle'] },
                '&:active': { backgroundColor: colors['primary-subtle'] },
              },
            },
            {
              props: { variant: 'outlined', color: 'primary' },
              style: {
                color: colors['primary-text'],
                borderColor: colors['primary-edge'],
                '&:active': { backgroundColor: colors['primary-subtle'] },
              },
            },
          ],
        },
      },
    },
    // An app bar stands on the page, its foot a hairline, with no shadow.
    MuiAppBar: {
      defaultProps: { elevation: 0 },
      styleOverrides: {
        root: {
          backgroundColor: colors.page,
          color: colors.text,
          borderBottom: `1px solid ${colors.border}`,
        },
      },
    },
    // Instrument draws depth with edges, never a gradient, so a dark sheet takes no elevation overlay.
    MuiPaper: { styleOverrides: { root: { backgroundImage: 'none' } } },
    MuiCard: {
      styleOverrides: {
        root: { borderRadius: radius.module, border: `1px solid ${colors.border}` },
      },
    },
    MuiBackdrop: {
      styleOverrides: {
        root: {
          variants: [{ props: { invisible: false }, style: { backgroundColor: colors.scrim } }],
        },
      },
    },
    MuiDialog: {
      styleOverrides: {
        paper: {
          borderRadius: radius.module,
          [PHONE]: {
            margin: 0,
            width: '100%',
            maxWidth: '100%',
            borderBottomLeftRadius: 0,
            borderBottomRightRadius: 0,
          },
        },
        // On a phone a dialog is a sheet that rises from the bottom edge.
        container: { [PHONE]: { alignItems: 'flex-end' } },
      },
    },
    // A tooltip is an overlay: text on the raised surface, edged by a hairline, under the one soft shadow.
    MuiTooltip: {
      styleOverrides: {
        tooltip: {
          backgroundColor: colors['surface-raised'],
          color: colors.text,
          border: `1px solid ${colors.border}`,
          borderRadius: radius.plate,
          boxShadow: overlay,
        },
        arrow: {
          color: colors['surface-raised'],
          '&::before': { border: `1px solid ${colors.border}` },
        },
      },
    },
    // A row of a table's body takes the sunken ground under the pointer.
    MuiTableRow: {
      styleOverrides: {
        root: {
          [`.${tableBodyClasses.root} &:hover`]: { backgroundColor: colors['surface-sunken'] },
        },
      },
    },
    MuiTableCell: {
      styleOverrides: {
        root: { borderBottomColor: colors.border },
        // A table's head names its columns in sentence case, at weight 600 in text, with no fill.
        head: {
          ...style(instrument.typography.variants.field),
          color: colors.text,
        },
      },
    },
    MuiAlert: {
      styleOverrides: {
        root: {
          position: 'relative',
          borderRadius: radius.control,
          variants: [
            ...ALERTS.map(([severity, role]) => ({
              props: { variant: 'standard' as const, severity },
              style: {
                backgroundColor: colors[`${role}-subtle`],
                color: colors.text,
                border: `1px solid ${colors[`${role}-border`]}`,
                paddingInlineStart: SIGNAL_BAR + BAR_GAP,
                [`& .${alertTitleClasses.root}`]: { color: colors[`${role}-text`] },
                [`& .${alertClasses.icon}`]: { color: colors[`${role}-mark`] },
                '&::before': {
                  content: '""',
                  position: 'absolute',
                  insetBlock: -1,
                  insetInlineStart: -1,
                  width: SIGNAL_BAR,
                  borderRadius: `${String(radius.control)}px 0 0 ${String(radius.control)}px`,
                  background: colors[`${role}-mark`],
                },
              },
            })),
            // A caution wears hazard tape in place of its signal bar.
            {
              props: { variant: 'standard' as const, severity: 'warning' as const },
              style: {
                paddingInlineStart: HAZARD_BAR + BAR_GAP,
                '&::before': {
                  width: HAZARD_BAR,
                  background: `repeating-linear-gradient(-45deg, ${colors.hazard} 0 4px, ${colors['on-hazard']} 4px 8px)`,
                },
              },
            },
          ],
        },
      },
    },
    MuiTypography: {
      defaultProps: {
        variantMapping: {
          code: 'code',
          label: 'span',
          field: 'span',
          value: 'span',
          readout: 'span',
        },
      },
    },
  };
}

/**
 * Builds the application theme from NCode Brand's Instrument and the optional runtime {@link BrandingConfig}. A
 * tenant's colors pass through `deriveBrand`, which holds every pairing they touch at its contrast floor and reads a
 * color it cannot parse as NCode Blue, so the theme never throws. A branding without a mode follows the reader's system
 * mode. Branding is injected at runtime, never at build time, so one bundle themes every tenant.
 */
export function createAppTheme(branding?: BrandingConfig, options: AppThemeOptions = {}): Theme {
  const mode: ColorMode = branding?.mode ?? options.systemMode ?? 'light';
  const derived = deriveBrand(branding?.primaryColor, branding?.secondaryColor)[mode];
  const colors: InstrumentColors = { ...instrument.palette[mode].instrument, ...derived };
  return createTheme({
    palette: paletteOf(mode, derived, colors),
    typography: TYPOGRAPHY,
    shape: { borderRadius: instrument.shape.borderRadius },
    spacing: instrument.spacing,
    shadows: instrument.shadows[mode] as Shadows,
    breakpoints: BREAKPOINTS,
    transitions: transitionsOf(options.reducedMotion === true),
    components: componentsOf(mode, colors, options.reducedMotion === true),
    instrument: MEASURES,
  });
}
