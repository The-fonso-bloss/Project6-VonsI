//! Diagnostics: the run's numbers on the picture, laid out as a frame-rate
//! overlay after MangoHud's: the frame rate large, then the frame's numbers,
//! a graph of the last frames' times, the GPU and its memory, the CPU and
//! its cores' use, the PC's memory, and the keys held down (in place of
//! the ray-tracing numbers, which we do not measure). On by default (`VICTORY_PANEL=0`
//! turns it off; F3 shows and hides it while our window has the focus).
//!
//! shortcut: the colours are the panel's own, not the title's: white on
//! black, the frame rate and the graph green, the cores blue. A line is made
//! again twice a second from the counters of the frame-rate line, the memory
//! and textures; a frame itself only copies the box out of a buffer in the
//! card's memory. The GPU's name comes from the host's adapter, the CPU's
//! name from the processor, its use from the processor's counters per core
//! (`NtQuerySystemInformation`), and the memory from the PC's counters.
//! Copied onto the swap chain's buffer, behind the title's picture: saved
//! frames and the frame recorder see the title's own.

use std::collections::VecDeque;
use std::sync::OnceLock;
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::{Duration, Instant};

use windows::Win32::Graphics::Direct3D12::*;
use windows::Win32::Graphics::Dxgi::Common::*;
use windows::Win32::Graphics::Dxgi::*;
use windows_sys::Win32::System::SystemInformation::{
    GetSystemInfo, GlobalMemoryStatusEx, MEMORYSTATUSEX, SYSTEM_INFO,
};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{GetAsyncKeyState, VK_F3};
use windows_sys::Win32::UI::WindowsAndMessaging::{GetForegroundWindow, GetWindowThreadProcessId};

use super::{Host, HostList, transition};

/// How often the numbers change.
const EVERY: Duration = Duration::from_millis(500);

/// A character's dots, and with the space beside and below it.
const GLYPH: (u32, u32) = (5, 7);
const CELL: (u32, u32) = (6, 9);
/// Characters in a line, and the box's rim in dots.
const COLUMNS: u32 = 40;
const RIM: u32 = 3;
/// The big frame-rate line (two cells), the graph (three) and the rows of
/// text between them.
const TOP: u32 = 2 * CELL.1;
const GRAPH: u32 = 3 * CELL.1;
/// The rows of text: the frame's numbers, the GPU, its memory, the CPU,
/// the cores' meter, the PC's memory and the keys held down (eight).
const ROWS: u32 = 8;
/// The box in dots.
const WIDE: u32 = COLUMNS * CELL.0;
const TALL: u32 = TOP + ROWS * CELL.1 + GRAPH + 2 * RIM;


/// The frame times kept for the graph (two dots each) and the graph's
/// highest, over frame times up to [`GRAPH_MOST`] milliseconds.
const SAMPLES: usize = 120;
const GRAPH_MOST: f64 = 50.0;

/// The texts are put into one of these in turn: the card reads the others,
/// at most half a second old.
const UPLOADS: usize = 4;

// The processor's counters (`SystemProcessorPerformanceInformation`).
#[link(name = "ntdll")]
unsafe extern "system" {
    fn NtQuerySystemInformation(class: u32, info: *mut std::ffi::c_void, len: u32, out: *mut u32) -> i32;
}

fn asked() -> bool {
    crate::toggled!("VICTORY_PANEL")
}

/// Whether it is shown now.
fn shown() -> &'static AtomicBool {
    static SHOWN: OnceLock<AtomicBool> = OnceLock::new();
    SHOWN.get_or_init(|| AtomicBool::new(asked()))
}

/// F3 was pressed since the last call, with one of our windows in front.
fn pressed() -> bool {
    static DOWN: AtomicBool = AtomicBool::new(false);
    // SAFETY: a plain query.
    let down = unsafe { GetAsyncKeyState(i32::from(VK_F3)) } < 0;
    if DOWN.swap(down, Ordering::Relaxed) || !down {
        return false;
    }
    let mut process = 0;
    // SAFETY: plain queries; room for the answer.
    unsafe { GetWindowThreadProcessId(GetForegroundWindow(), &mut process) };
    process == std::process::id()
}

/// The keys the panel names (a key's name as the titles' own screens show
/// it: `SHIFT`, `SPACE`, `UP`, `F1`...).
#[rustfmt::skip]
const KEYS: [(u8, &str); 63] = [
    (0xA0, "SHIFT"), (0xA1, "SHIFT"),
    (0xA2, "CTRL"), (0xA3, "CTRL"),
    (0xA4, "ALT"), (0xA5, "ALT"),
    (0x09, "TAB"), (0x1B, "ESC"), (0x20, "SPACE"), (0x0D, "ENTER"), (0x08, "BACK"),
    (0x26, "UP"), (0x28, "DOWN"), (0x25, "LEFT"), (0x27, "RIGHT"),
    (0x70, "F1"), (0x71, "F2"), (0x72, "F3"), (0x73, "F4"),
    (0x74, "F5"), (0x75, "F6"), (0x76, "F7"), (0x77, "F8"),
    (0x78, "F9"), (0x79, "F10"), (0x7A, "F11"), (0x7B, "F12"),
    (b'0', "0"), (b'1', "1"), (b'2', "2"), (b'3', "3"), (b'4', "4"),
    (b'5', "5"), (b'6', "6"), (b'7', "7"), (b'8', "8"), (b'9', "9"),
    (b'A', "A"), (b'B', "B"), (b'C', "C"), (b'D', "D"), (b'E', "E"),
    (b'F', "F"), (b'G', "G"), (b'H', "H"), (b'I', "I"), (b'J', "J"),
    (b'K', "K"), (b'L', "L"), (b'M', "M"), (b'N', "N"), (b'O', "O"),
    (b'P', "P"), (b'Q', "Q"), (b'R', "R"), (b'S', "S"), (b'T', "T"),
    (b'U', "U"), (b'V', "V"), (b'W', "W"), (b'X', "X"), (b'Y', "Y"),
    (b'Z', "Z"),
];

/// The keys held down now, by name, separated by spaces (a title's own
/// screens show the same names on the keys they ask for).
fn held_keys() -> String {
    let mut names: Vec<&str> = Vec::new();
    for (vk, name) in KEYS {
        // SAFETY: a plain query.
        if unsafe { GetAsyncKeyState(i32::from(vk)) } < 0 && !names.contains(&name) {
            names.push(name);
        }
    }
    names.join(" ")
}

/// Seven rows of five dots, the leftmost the highest bit.
#[rustfmt::skip]
const fn glyph(c: u8) -> [u8; 7] {
    match c {
        b'0' => [0b01110, 0b10001, 0b10011, 0b10101, 0b11001, 0b10001, 0b01110],
        b'1' => [0b00100, 0b01100, 0b00100, 0b00100, 0b00100, 0b00100, 0b01110],
        b'2' => [0b01110, 0b10001, 0b00001, 0b00110, 0b01000, 0b10000, 0b11111],
        b'3' => [0b11110, 0b00001, 0b00001, 0b01110, 0b00001, 0b00001, 0b11110],
        b'4' => [0b00010, 0b00110, 0b01010, 0b10010, 0b11111, 0b00010, 0b00010],
        b'5' => [0b11111, 0b10000, 0b11110, 0b00001, 0b00001, 0b10001, 0b01110],
        b'6' => [0b00110, 0b01000, 0b10000, 0b11110, 0b10001, 0b10001, 0b01110],
        b'7' => [0b11111, 0b00001, 0b00010, 0b00010, 0b00100, 0b00100, 0b00100],
        b'8' => [0b01110, 0b10001, 0b10001, 0b01110, 0b10001, 0b10001, 0b01110],
        b'9' => [0b01110, 0b10001, 0b10001, 0b01111, 0b00001, 0b00010, 0b01100],
        b'A' => [0b00100, 0b01010, 0b10001, 0b10001, 0b11111, 0b10001, 0b10001],
        b'B' => [0b11110, 0b10001, 0b10001, 0b11110, 0b10001, 0b10001, 0b11110],
        b'C' => [0b01111, 0b10000, 0b10000, 0b10000, 0b10000, 0b10000, 0b01111],
        b'D' => [0b11110, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b11110],
        b'E' => [0b11111, 0b10000, 0b10000, 0b11110, 0b10000, 0b10000, 0b11111],
        b'F' => [0b11111, 0b10000, 0b10000, 0b11110, 0b10000, 0b10000, 0b10000],
        b'G' => [0b01111, 0b10000, 0b10000, 0b10011, 0b10001, 0b10001, 0b01111],
        b'H' => [0b10001, 0b10001, 0b10001, 0b11111, 0b10001, 0b10001, 0b10001],
        b'I' => [0b01110, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b01110],
        b'J' => [0b00111, 0b00010, 0b00010, 0b00010, 0b00010, 0b10010, 0b01100],
        b'K' => [0b10001, 0b10010, 0b10100, 0b11000, 0b10100, 0b10010, 0b10001],
        b'L' => [0b10000, 0b10000, 0b10000, 0b10000, 0b10000, 0b10000, 0b11111],
        b'M' => [0b10001, 0b11011, 0b10101, 0b10101, 0b10001, 0b10001, 0b10001],
        b'N' => [0b10001, 0b11001, 0b11001, 0b10101, 0b10011, 0b10011, 0b10001],
        b'O' => [0b01110, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01110],
        b'P' => [0b11110, 0b10001, 0b10001, 0b11110, 0b10000, 0b10000, 0b10000],
        b'Q' => [0b01110, 0b10001, 0b10001, 0b10001, 0b10101, 0b10010, 0b01101],
        b'R' => [0b11110, 0b10001, 0b10001, 0b11110, 0b10100, 0b10010, 0b10001],
        b'S' => [0b01111, 0b10000, 0b10000, 0b01110, 0b00001, 0b00001, 0b11110],
        b'T' => [0b11111, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100],
        b'U' => [0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01110],
        b'V' => [0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b01010, 0b00100],
        b'W' => [0b10001, 0b10001, 0b10001, 0b10101, 0b10101, 0b11011, 0b10001],
        b'X' => [0b10001, 0b10001, 0b01010, 0b00100, 0b01010, 0b10001, 0b10001],
        b'Y' => [0b10001, 0b10001, 0b01010, 0b00100, 0b00100, 0b00100, 0b00100],
        b'Z' => [0b11111, 0b00001, 0b00010, 0b00100, 0b01000, 0b10000, 0b11111],
        b'.' => [0, 0, 0, 0, 0, 0b01100, 0b01100],
        b'/' => [0b00001, 0b00010, 0b00010, 0b00100, 0b01000, 0b01000, 0b10000],
        b'-' => [0, 0, 0, 0b11111, 0, 0, 0],
        b'|' => [0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100, 0b00100],
        b'%' => [0b11001, 0b11010, 0b00010, 0b00100, 0b01000, 0b01011, 0b10011],
        b' ' => [0; 7],
        _ => [0b11111, 0b10001, 0b10001, 0b10001, 0b10001, 0b10001, 0b11111],
    }
}

/// Pixels to a dot for a picture that high: a 720-line screenshot of it
/// shows one and a third.
fn scale(height: u32) -> u32 {
    (height / 540).max(1)
}

/// The panel's inks.
#[derive(Clone, Copy, PartialEq, Eq)]
#[repr(u8)]
enum Ink {
    /// Behind everything.
    Black,
    /// The names and the numbers.
    White,
    /// The frame rate and the graph.
    Green,
    /// The names of the GPU and the CPU, and the cores.
    Blue,
    /// The separations.
    Dim,
    /// The graph's and the meters' boxes.
    Dark,
}

/// The inks' colours (red, green, blue, alpha).
const INKS: [(u8, u8, u8, u8); 6] = [
    (0x00, 0x00, 0x00, 0xFF),
    (0xFF, 0xFF, 0xFF, 0xFF),
    (0x9E, 0xE0, 0x4B, 0xFF),
    (0x4A, 0xA3, 0xF0, 0xFF),
    (0x66, 0x66, 0x66, 0xFF),
    (0x14, 0x14, 0x14, 0xFF),
];

/// A row of the panel: its text (in the inks given), the graph of the last
/// frame times, or the cores' meter (each 0 to 5).
enum Row {
    Fps(String, String),
    Text(Vec<(Ink, String)>, Option<(Ink, String)>),
    Graph(Vec<f32>),
    Cores(Vec<u8>),
}

/// `value`'s bits as a binary16 (near enough for colours from 0 to 1).
fn half_bits(value: f32) -> u16 {
    let bits = value.to_bits();
    let sign = ((bits >> 16) & 0x8000) as u16;
    let exponent = ((bits >> 23) & 0xFF) as i32 - 127 + 15;
    let mantissa = bits & 0x7F_FFFF;
    if exponent >= 0x1F {
        sign | 0x7C00
    } else if exponent <= 0 {
        sign
    } else {
        sign | ((exponent as u16) << 10) | ((mantissa >> 13) as u16)
    }
}

/// A format's palette: the inks' bytes in its pixels.
struct Palette {
    bytes: usize,
    inks: [[u8; 8]; 6],
}

impl Palette {
    fn get(&self, ink: u8) -> &[u8] {
        &self.inks[usize::from(ink)][..self.bytes]
    }
}

/// The palette of `format`, `None` for a format we cannot paint in.
fn palette(format: DXGI_FORMAT) -> Option<Palette> {
    let mut palette = Palette {
        bytes: 4,
        inks: [[0; 8]; 6],
    };
    match format {
        DXGI_FORMAT_R8G8B8A8_UNORM | DXGI_FORMAT_B8G8R8A8_UNORM => {
            let bgra = format == DXGI_FORMAT_B8G8R8A8_UNORM;
            for (ink, &(r, g, b, a)) in INKS.iter().enumerate() {
                palette.inks[ink][..4].copy_from_slice(&[b, g, r, a]);
                if !bgra {
                    palette.inks[ink][..4].copy_from_slice(&[r, g, b, a]);
                }
            }
        }
        DXGI_FORMAT_R10G10B10A2_UNORM => {
            for (ink, &(r, g, b, a)) in INKS.iter().enumerate() {
                let word = (u32::from(r) << 2)
                    | (u32::from(g) << 12)
                    | (u32::from(b) << 22)
                    | ((u32::from(a) >> 6) << 30);
                palette.inks[ink][..4].copy_from_slice(&word.to_le_bytes());
            }
        }
        DXGI_FORMAT_R16G16B16A16_FLOAT => {
            palette.bytes = 8;
            for (ink, &(r, g, b, a)) in INKS.iter().enumerate() {
                for (i, value) in [r, g, b, a].into_iter().enumerate() {
                    let half = half_bits(f32::from(value) / 255.0).to_le_bytes();
                    palette.inks[ink][i * 2..][..2].copy_from_slice(&half);
                }
            }
        }
        _ => return None,
    }
    Some(palette)
}

/// A dot of a box `wide` dots across.
fn plot(grid: &mut [u8], wide: u32, x: u32, y: u32, ink: Ink) {
    if x < wide {
        let at = (y * wide + x) as usize;
        if let Some(dot) = grid.get_mut(at) {
            *dot = ink as u8;
        }
    }
}

/// Paints `text`'s dots into `grid` (`wide` dots across) at (`x`, `y`); `big`
/// letters are twice as high and wide, each dot taking two of each way.
fn put(grid: &mut [u8], wide: u32, x: u32, y: u32, ink: Ink, text: &str, big: bool) {
    let step = if big { 2 } else { 1 };
    for (i, c) in text.bytes().enumerate() {
        let left = x + i as u32 * CELL.0 * step;
        for row in 0..GLYPH.1 {
            let bits = glyph(c.to_ascii_uppercase())[row as usize];
            for column in 0..GLYPH.0 {
                if bits >> (GLYPH.0 - 1 - column) & 1 == 0 {
                    continue;
                }
                for dy in 0..step {
                    for dx in 0..step {
                        plot(grid, wide, left + column * step + dx, y + row * step + dy, ink);
                    }
                }
            }
        }
    }
}

/// The rows' dots: the frame rate large with its time and size in the
/// corner, the rows of text (each its own right-hand text), the graph and
/// the cores' meter.
fn composed(rows: &[Row]) -> Vec<u8> {
    let mut grid = vec![Ink::Black as u8; (WIDE * TALL) as usize];
    let mut y = RIM;
    for row in rows {
        match row {
            Row::Fps(fps, right) => {
                put(&mut grid, WIDE, RIM, y + CELL.1 / 2, Ink::Green, fps, true);
                let left = WIDE.saturating_sub(RIM + right.len() as u32 * CELL.0);
                put(&mut grid, WIDE, left, y + CELL.1 / 2, Ink::White, right, false);
            }
            Row::Text(parts, right) => {
                let mut x = RIM;
                for (ink, text) in parts {
                    put(&mut grid, WIDE, x, y, *ink, text, false);
                    x += text.len() as u32 * CELL.0;
                }
                if let Some((ink, text)) = right {
                    let left = WIDE.saturating_sub(RIM + text.len() as u32 * CELL.0);
                    put(&mut grid, WIDE, left, y, *ink, text, false);
                }
            }
            Row::Graph(samples) => {
                // The dark box, and a green bar for each sample, twice as
                // high as the frame's time over `GRAPH_MOST`.
                for row in 0..GRAPH {
                    for x in RIM..WIDE - RIM {
                        plot(&mut grid, WIDE, x, y + row, Ink::Dark);
                    }
                }
                for (i, ms) in samples.iter().take(SAMPLES).enumerate() {
                    let x = RIM + i as u32 * 2;
                    let most = GRAPH - 5;
                    let high = ((f64::from(*ms) / GRAPH_MOST) * f64::from(most))
                        .round()
                        .clamp(0.0, f64::from(most)) as u32;
                    for k in 0..high {
                        let row = y + GRAPH - 3 - k;
                        plot(&mut grid, WIDE, x, row, Ink::Green);
                        plot(&mut grid, WIDE, x + 1, row, Ink::Green);
                    }
                }
            }
            Row::Cores(levels) => {
                let mut x = RIM;
                for &level in levels {
                    let top = GLYPH.1 - u32::from(level) * GLYPH.1 / 5;
                    for row in 0..GLYPH.1 {
                        let ink = if row >= top { Ink::Blue } else { Ink::Dark };
                        for dx in 0..3 {
                            plot(&mut grid, WIDE, x + dx, y + row, ink);
                        }
                    }
                    x += 4;
                    if x + 3 > WIDE - RIM {
                        break;
                    }
                }
            }
        }
        y += match row {
            Row::Fps(..) => TOP,
            Row::Graph(..) => GRAPH,
            _ => CELL.1,
        };
    }
    grid
}

/// `grid` (a box `wide` by `tall` dots) as pixels, `scale` of each dot
/// each way, rows `pitch` bytes.
fn painted(
    grid: &[u8],
    palette: &Palette,
    scale: u32,
    pitch: usize,
    (wide, tall): (u32, u32),
) -> Vec<u8> {
    let (bytes, height) = (palette.bytes, tall * scale);
    let mut out = vec![0; pitch * height as usize];
    for y in 0..tall {
        for x in 0..wide {
            let ink = palette.get(grid[(y * wide + x) as usize]);
            for i in 0..scale {
                let top = pitch * (y * scale + i) as usize + (x * scale) as usize * bytes;
                for j in 0..scale as usize {
                    out[top + j * bytes..][..bytes].copy_from_slice(ink);
                }
            }
        }
    }
    out
}

/// The counters read for it. They grow, and go back to 0 with the frame-rate
/// line (right behind a look of ours).
#[derive(Clone, Copy, Default)]
struct Counters([u64; COUNTERS]);

const COUNTERS: usize = 11;

impl Counters {
    fn now() -> Counters {
        use super::{CARD_CLOCK_US, COPY_BACK, PREPARING};
        use crate::copystat::{C, peek};
        let get = |a: &std::sync::atomic::AtomicU64| a.load(Ordering::Relaxed);
        Counters([
            super::worked(),
            get(&CARD_CLOCK_US[0]),
            get(&CARD_CLOCK_US[1]),
            get(&CARD_CLOCK_US[2]),
            get(&PREPARING[3]),
            get(&COPY_BACK[0]),
            get(&COPY_BACK[1]),
            get(&crate::shadow::CARD_STATS[0]),
            crate::draw::dropped_now(),
            peek(C::RecordNs),
            crate::draw::drawn(),
        ])
    }

    /// What came since `before`, per frame.
    fn since(self, before: Counters, frames: f64) -> [f64; COUNTERS] {
        let mut out = [0.0; COUNTERS];
        for (i, out) in out.iter_mut().enumerate() {
            let (was, is) = (before.0[i], self.0[i]);
            *out = if is >= was { is - was } else { is } as f64 / frames;
        }
        out
    }
}

/// What a line says: what came since the last one per frame, the frame's
/// time and the line's longest, and the frame rate with the 1% low (fps) and
/// the best (fps).
#[derive(Clone, Copy, Default)]
struct Numbers {
    c: [f64; COUNTERS],
    ms: f64,
    last: f64,
    fps: f64,
    low: u32,
    max: u32,
}

/// `text` cut to one line (the panel's `COLUMNS` characters).
fn cut(text: String) -> String {
    text.chars().take(COLUMNS as usize).collect()
}

/// The GPU's name (from the host's adapter).
fn gpu_name() -> Option<String> {
    static NAME: OnceLock<Option<String>> = OnceLock::new();
    NAME.get_or_init(|| {
        // SAFETY: a plain query; the newest adapter's description.
        let desc = unsafe {
            CreateDXGIFactory1::<IDXGIFactory1>()
                .ok()?
                .EnumAdapters1(0)
                .ok()?
                .GetDesc1()
                .ok()?
        };
        let len = desc.Description.iter().position(|&c| c == 0).unwrap_or(desc.Description.len());
        let name = String::from_utf16_lossy(&desc.Description[..len]).trim().to_owned();
        (!name.is_empty()).then_some(name)
    })
    .clone()
}

/// The processor's name, from the brand string the processor reports.
fn cpu_name() -> &'static str {
    static NAME: OnceLock<String> = OnceLock::new();
    NAME.get_or_init(|| {
        #[cfg(target_arch = "x86_64")]
        {
            use std::arch::x86_64::__cpuid;
            let mut brand = [0u8; 48];
            for (i, leaf) in [0x8000_0002_u32, 0x8000_0003, 0x8000_0004].into_iter().enumerate() {
                // Every x86_64 processor has the brand string leaves.
                let r = __cpuid(leaf);
                for (j, value) in [r.eax, r.ebx, r.ecx, r.edx].into_iter().enumerate() {
                    brand[i * 16 + j * 4..][..4].copy_from_slice(&value.to_le_bytes());
                }
            }
            String::from_utf8_lossy(&brand).trim_end_matches('\0').trim().to_owned()
        }
        #[cfg(not(target_arch = "x86_64"))]
        {
            "CPU".into()
        }
    })
}

/// The processor's use: each core's (0 to 5), and all of them together, in
/// per cent. Every core's busy and idle time so far is asked for, and the
/// difference from the last call is this line's use.
fn usage() -> (Vec<u8>, f64) {
    /// `SystemProcessorPerformanceInformation`.
    const CLASS: u32 = 8;
    #[repr(C)]
    #[derive(Clone, Copy, Default)]
    struct Core {
        idle: i64,
        kernel: i64,
        user: i64,
        dpc: i64,
        interrupt: i64,
        count: u32,
        reserved: u32,
    }
    static BEFORE: std::sync::Mutex<Vec<Core>> = std::sync::Mutex::new(Vec::new());
    // SAFETY: plain data, filled in by the call.
    let mut info: SYSTEM_INFO = unsafe { std::mem::zeroed() };
    // SAFETY: a valid out pointer.
    unsafe { GetSystemInfo(&mut info) };
    let count = info.dwNumberOfProcessors.max(1) as usize;
    let mut now = vec![Core::default(); count];
    let mut written = 0u32;
    // SAFETY: room for `count` cores.
    let failed = unsafe {
        NtQuerySystemInformation(CLASS, now.as_mut_ptr().cast(), (count * size_of::<Core>()) as u32, &mut written)
    };
    if failed != 0 {
        return (Vec::new(), 0.0);
    }
    let mut before = BEFORE.lock().unwrap_or_else(std::sync::PoisonError::into_inner);
    let mut levels = Vec::with_capacity(count);
    let mut sum = 0.0;
    for (i, core) in now.iter().enumerate() {
        let was = before.get(i).copied().unwrap_or_default();
        let busy = (core.kernel + core.user - core.idle) - (was.kernel + was.user - was.idle);
        let all = (core.kernel + core.user) - (was.kernel + was.user);
        let used = if all > 0 { (busy as f64 / all as f64).clamp(0.0, 1.0) } else { 0.0 };
        sum += used;
        levels.push((used * 5.0).ceil() as u8);
    }
    *before = now;
    (levels, sum / count as f64 * 100.0)
}

/// The PC's memory: all of it, and what is free (bytes).
fn memory() -> (u64, u64) {
    // SAFETY: plain data the call fills in.
    let mut m: MEMORYSTATUSEX = unsafe { std::mem::zeroed() };
    m.dwLength = size_of::<MEMORYSTATUSEX>() as u32;
    // SAFETY: a sized structure.
    if unsafe { GlobalMemoryStatusEx(&mut m) } == 0 {
        return (0, 0);
    }
    (m.ullTotalPhys, m.ullAvailPhys)
}

/// The panel's rows of `numbers`, `samples` and the `host`'s devices, at
/// (`width`, `height`).
fn rows(
    numbers: &Numbers,
    samples: &VecDeque<f32>,
    host: &Host,
    (width, height): (u32, u32),
    keys: &str,
) -> Vec<Row> {
    let [budget, used, _, shared] = host.video_memory().unwrap_or_default();
    let gb = |bytes: u64| bytes as f64 / (1u64 << 30) as f64;
    let (working, _) = crate::copystat::process_memory();
    let (total, free) = memory();
    let (levels, cpu) = usage();
    let c = &numbers.c;
    let idle = (c[1] / 1e3).min(numbers.ms);
    let busy = numbers.ms - idle;
    let load = if numbers.ms > 0.0 { busy / numbers.ms * 100.0 } else { 0.0 };
    let name = gpu_name().unwrap_or_else(|| "GPU".into()).to_uppercase();
    vec![
        Row::Fps(
            format!("{:.0} FPS", numbers.fps),
            format!("{:.1}|{}X{}", numbers.ms, width, height),
        ),
        Row::Text(
            vec![
                (Ink::White, format!("DRW {:.0}", c[10])),
                (Ink::Dim, " | ".into()),
                (Ink::White, format!("DRP {:.0}", c[8])),
                (Ink::Dim, " | ".into()),
                (Ink::White, format!("GPU {busy:.0}MS")),
            ],
            None,
        ),
        Row::Text(
            vec![
                (Ink::White, format!("FRM {:.0}", numbers.last)),
                (Ink::Dim, " | ".into()),
                (Ink::White, format!("SUB {:.0}", c[0] / 1e3)),
                (Ink::Dim, " | 1% ".into()),
                (Ink::White, format!("{}", numbers.low)),
                (Ink::Dim, " | MAX ".into()),
                (Ink::White, format!("{}", numbers.max)),
            ],
            None,
        ),
        Row::Graph(samples.iter().copied().collect()),
        Row::Text(
            vec![(Ink::Blue, "GPU ".into()), (Ink::White, cut(format!("{name} {load:.0}%")))],
            None,
        ),
        Row::Text(
            vec![
                (Ink::Blue, "VRAM ".into()),
                (Ink::White, format!("{:.1}/{:.1}G", gb(used), gb(budget))),
                (Ink::Dim, " | SHR ".into()),
                (Ink::White, format!("{:.1}G", gb(shared))),
            ],
            None,
        ),
        // The keys held down, as the console's own screens show the keys
        // they ask for (the ray-tracing and bus numbers are not ours to
        // measure, and were dashes).
        Row::Text(
            vec![(Ink::Blue, "KEY ".into()), (Ink::White, cut(keys.to_owned()))],
            None,
        ),
        Row::Text(
            vec![(Ink::Blue, "CPU ".into()), (Ink::White, cut(format!("{} {cpu:.0}%", cpu_name())))],
            None,
        ),
        Row::Cores(levels),
        Row::Text(
            vec![
                (Ink::Blue, "RAM ".into()),
                (Ink::White, format!("{:.1}/{:.1}G", gb(total - free), gb(total))),
                (Ink::Dim, " | APP ".into()),
                (Ink::White, format!("{:.1}G", gb(working))),
            ],
            None,
        ),
    ]
}

/// The buffers of a box that size and format.
struct Buffers {
    format: DXGI_FORMAT,
    scale: u32,
    /// The box's size in dots.
    wide: u32,
    tall: u32,
    pitch: u32,
    palette: Palette,
    uploads: Vec<(ID3D12Resource, *mut u8)>,
    card: ID3D12Resource,
    /// The state the card's buffer is in (common when made, then the
    /// copy's source).
    state: D3D12_RESOURCE_STATES,
    /// The upload written last.
    turn: usize,
    /// It is not in the card's buffer yet.
    fresh: bool,
}

// SAFETY: free-threaded resources, and memory only written under the presenter's lock.
unsafe impl Send for Buffers {}

impl Buffers {
    fn new(
        host: &Host,
        format: DXGI_FORMAT,
        scale: u32,
        (wide, tall): (u32, u32),
    ) -> Option<Buffers> {
        let palette = palette(format)?;
        let (width, height) = (wide * scale, tall * scale);
        let pitch = (width * palette.bytes as u32).next_multiple_of(256);
        let bytes = u64::from(pitch) * u64::from(height);
        let uploads = (0..UPLOADS).map(|_| host.upload_buffer(bytes)).collect::<Option<Vec<_>>>()?;
        let heap = D3D12_HEAP_PROPERTIES {
            Type: D3D12_HEAP_TYPE_DEFAULT,
            ..Default::default()
        };
        let desc = D3D12_RESOURCE_DESC {
            Dimension: D3D12_RESOURCE_DIMENSION_BUFFER,
            Width: bytes,
            Height: 1,
            DepthOrArraySize: 1,
            MipLevels: 1,
            SampleDesc: DXGI_SAMPLE_DESC { Count: 1, Quality: 0 },
            Layout: D3D12_TEXTURE_LAYOUT_ROW_MAJOR,
            ..Default::default()
        };
        let mut card: Option<ID3D12Resource> = None;
        // SAFETY: plain creation of a buffer.
        unsafe {
            host.device
                .CreateCommittedResource(&heap, D3D12_HEAP_FLAG_NONE, &desc, D3D12_RESOURCE_STATE_COMMON, None, &mut card)
                .ok()?;
        }
        Some(Buffers {
            format,
            scale,
            wide,
            tall,
            pitch,
            palette,
            uploads,
            card: card?,
            state: D3D12_RESOURCE_STATE_COMMON,
            turn: 0,
            fresh: false,
        })
    }

    fn write(&mut self, grid: &[u8]) {
        let picture = painted(
            grid,
            &self.palette,
            self.scale,
            self.pitch as usize,
            (self.wide, self.tall),
        );
        self.turn = (self.turn + 1) % UPLOADS;
        // SAFETY: a mapped upload buffer of the picture's size, which the card read a second or more ago.
        unsafe { std::ptr::copy_nonoverlapping(picture.as_ptr(), self.uploads[self.turn].1, picture.len()) };
        self.fresh = true;
    }
}

/// The panel of a presenter.
pub(super) struct Panel {
    since: Instant,
    frames: u32,
    last: Instant,
    /// The last frame's time, in milliseconds.
    last_ms: f64,
    /// The frame times of the last [`SAMPLES`] frames, oldest first.
    samples: VecDeque<f32>,
    before: Counters,
    numbers: Option<Numbers>,
    /// The keys that were held down when the picture was last made.
    keys: String,
    changed: bool,
    buffers: Option<Buffers>,
    failed: bool,
}

impl Panel {
    pub(super) fn new() -> Panel {
        let now = Instant::now();
        Panel {
            since: now,
            frames: 0,
            last: now,
            last_ms: 0.0,
            samples: VecDeque::new(),
            before: Counters::default(),
            numbers: None,
            keys: String::new(),
            changed: false,
            buffers: None,
            failed: false,
        }
    }

    /// A frame was presented; `line`: the counters go back to 0 right behind
    /// this call. (Not shown it asks for the key's state and no more.)
    pub(super) fn frame(&mut self, line: bool) {
        if pressed() {
            shown().fetch_xor(true, Ordering::Relaxed);
        }
        if !shown().load(Ordering::Relaxed) {
            self.frames = 0;
            return;
        }
        let now = Instant::now();
        if self.frames == 0 && now - self.last > 2 * EVERY {
            // (Shown from here on.)
            (self.since, self.last, self.before) = (now, now, Counters::now());
            self.frames = 0;
            self.samples.clear();
        }
        let frame = now - self.last;
        self.frames += 1;
        self.last = now;
        self.last_ms = frame.as_secs_f64() * 1e3;
        self.samples.push_back(self.last_ms as f32);
        while self.samples.len() > SAMPLES {
            self.samples.pop_front();
        }
        let elapsed = now - self.since;
        if elapsed < EVERY && !(line && elapsed * 2 >= EVERY) {
            return;
        }
        let frames = f64::from(self.frames);
        let counters = Counters::now();
        let c = counters.since(self.before, frames);
        self.before = counters;
        let ms = elapsed.as_secs_f64() * 1e3 / frames;
        let mut times: Vec<f32> = self.samples.iter().copied().collect();
        times.sort_by(|a, b| b.total_cmp(a));
        let count = (times.len() / 100).max(1);
        let worst = times[..count].iter().sum::<f32>() / count as f32;
        let best = times.last().copied().unwrap_or(0.0);
        self.numbers = Some(Numbers {
            c,
            ms,
            last: self.last_ms,
            fps: 1e3 / ms.max(0.001),
            low: (1e3 / f64::from(worst.max(0.001))).round() as u32,
            max: (1e3 / f64::from(best.max(0.001))).round() as u32,
        });
        self.changed = true;
        (self.since, self.frames) = (now, 0);
    }

    /// Records the copy of the box onto `back`, a buffer of the swap chain of
    /// that size and format in the state to be copied into.
    pub(super) fn draw(
        &mut self,
        host: &Host,
        list: &HostList,
        back: &ID3D12Resource,
        (width, height): (u32, u32),
        format: DXGI_FORMAT,
    ) {
        let Some(numbers) = self.numbers else { return };
        if !shown().load(Ordering::Relaxed) || self.failed {
            return;
        }
        // The keys held down change the line's text: a new picture then,
        // even between the lines that make the numbers again.
        let keys = held_keys();
        if keys != self.keys {
            self.keys = keys;
            self.changed = true;
        }
        // Not the title's: the frame recorder leaves it out.
        let _ours = crate::replay::record::unrecorded();
        let scale = scale(height);
        if self.buffers.as_ref().is_none_or(|b| (b.format, b.scale) != (format, scale)) {
            // (What the card may still read stays: a picture's size changes once or twice in a run.)
            std::mem::forget(self.buffers.take());
            self.buffers = Buffers::new(host, format, scale, (WIDE, TALL));
            self.failed = self.buffers.is_none();
            self.changed = true;
        }
        let Some(buffers) = &mut self.buffers else { return };
        if std::mem::take(&mut self.changed) {
            let grid = composed(&rows(&numbers, &self.samples, host, (width, height), &self.keys));
            buffers.write(&grid);
        }
        let (w, h) = (buffers.wide * scale, buffers.tall * scale);
        let list = &list.list;
        // SAFETY: an open list and live resources; the box lies within both.
        unsafe {
            if std::mem::take(&mut buffers.fresh) {
                // A copy needs the buffer dealt with as its destination: it
                // was made neither in that state nor (after a picture before
                // it) the copy's source.
                list.ResourceBarrier(&[transition(
                    &buffers.card,
                    buffers.state,
                    D3D12_RESOURCE_STATE_COPY_DEST,
                )]);
                list.CopyResource(&buffers.card, &buffers.uploads[buffers.turn].0);
                list.ResourceBarrier(&[transition(
                    &buffers.card,
                    D3D12_RESOURCE_STATE_COPY_DEST,
                    D3D12_RESOURCE_STATE_COPY_SOURCE,
                )]);
                buffers.state = D3D12_RESOURCE_STATE_COPY_SOURCE;
            }
            let from = D3D12_TEXTURE_COPY_LOCATION {
                pResource: std::mem::transmute_copy(&buffers.card),
                Type: D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT,
                Anonymous: D3D12_TEXTURE_COPY_LOCATION_0 {
                    PlacedFootprint: D3D12_PLACED_SUBRESOURCE_FOOTPRINT {
                        Offset: 0,
                        Footprint: D3D12_SUBRESOURCE_FOOTPRINT {
                            Format: format,
                            Width: w,
                            Height: h,
                            Depth: 1,
                            RowPitch: buffers.pitch,
                        },
                    },
                },
            };
            let to = D3D12_TEXTURE_COPY_LOCATION {
                pResource: std::mem::transmute_copy(back),
                Type: D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX,
                Anonymous: D3D12_TEXTURE_COPY_LOCATION_0 { SubresourceIndex: 0 },
            };
            let part = D3D12_BOX {
                left: 0,
                top: 0,
                front: 0,
                right: w.min(width),
                bottom: h.min(height),
                back: 1,
            };
            list.CopyTextureRegion(&to, 0, 0, 0, &from, Some(&part));
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Every character the lines use has its own picture, and no two look
    /// alike.
    #[test]
    fn characters_differ() {
        let used: Vec<u8> = (b'0'..=b'9').chain(b'A'..=b'Z').chain(*b"./- |%").collect();
        for (i, a) in used.iter().enumerate() {
            assert_ne!(glyph(*a), glyph(b'#'), "{} has a picture", *a as char);
            assert!(glyph(*a).iter().all(|row| row >> GLYPH.0 == 0));
            for b in &used[i + 1..] {
                assert_ne!(glyph(*a), glyph(*b), "{} {}", *a as char, *b as char);
            }
        }
    }

    #[test]
    fn a_box_is_painted() {
        let rows = vec![
            Row::Fps("30 FPS".into(), "29.9|1280X720".into()),
            Row::Text(vec![(Ink::White, "I".into())], None),
            Row::Graph(vec![10.0, 20.0]),
            Row::Cores(vec![1, 5]),
        ];
        let grid = composed(&rows);
        assert_eq!(grid.len(), (WIDE * TALL) as usize);
        let palette = palette(DXGI_FORMAT_R8G8B8A8_UNORM).unwrap();
        let pitch = (WIDE * 4).next_multiple_of(256) as usize;
        let picture = painted(&grid, &palette, 1, pitch, (WIDE, TALL));
        assert_eq!(picture.len(), pitch * TALL as usize);
        let at = |x: u32, y: u32| &picture[y as usize * pitch + x as usize * 4..][..4];
        // The rim is black, and the frame rate's first dot green.
        assert_eq!(at(0, 0), palette.get(Ink::Black as u8));
        assert_eq!(at(RIM, RIM + CELL.1 / 2), palette.get(Ink::Green as u8));
        // The graph's box is dark above its bars, the bars green.
        let graph = RIM + TOP + CELL.1;
        assert_eq!(at(RIM, graph + GRAPH - 5), palette.get(Ink::Green as u8));
        assert_eq!(at(RIM + 2, graph + 1), palette.get(Ink::Dark as u8));
    }

    #[test]
    fn counters_that_went_back_to_nothing_count_from_there() {
        let (mut a, mut b) = (Counters::default(), Counters::default());
        (a.0[0], b.0[0]) = (10, 30);
        (a.0[1], b.0[1]) = (50, 20);
        let c = b.since(a, 10.0);
        assert_eq!((c[0], c[1]), (2.0, 2.0));
    }
}
