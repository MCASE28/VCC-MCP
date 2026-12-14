use crate::{
    Result,
    document::{Document, Material, Part, Shape},
    export,
    mesh::Mesh,
    render::{self, Frame},
};
use std::{
    cell::RefCell,
    path::{Path, PathBuf},
    ptr::{null, null_mut},
};
use windows_sys::Win32::{
    Foundation::{HWND, LPARAM, LRESULT, RECT, WPARAM},
    Graphics::Gdi::*,
    System::LibraryLoader::GetModuleHandleW,
    UI::{
        Input::KeyboardAndMouse::{GetKeyState, ReleaseCapture, SetCapture, VK_CONTROL, VK_SHIFT},
        WindowsAndMessaging::*,
    },
};

enum Content {
    Edit {
        doc: Document,
        path: PathBuf,
        selected: usize,
        dirty: bool,
    },
    View {
        mesh: Mesh,
        materials: Vec<Material>,
        name: String,
        room: bool,
    },
}

#[derive(Clone, Copy)]
enum Transform {
    Move,
    Rotate,
    Scale,
}

struct App {
    content: Content,
    transform: Transform,
    yaw: f32,
    pitch: f32,
    zoom: f32,
    drag: Option<(i32, i32)>,
    frame: Option<Frame>,
    note: String,
    smoke: bool,
}

thread_local! {
    static APP: RefCell<Option<App>> = const { RefCell::new(None) };
}

pub fn edit(path: &Path, smoke: bool) -> Result<()> {
    let doc = if path.try_exists()? {
        Document::load(path)?
    } else {
        Document::new()
    };
    open(
        Content::Edit {
            doc,
            path: path.to_owned(),
            selected: 0,
            dirty: false,
        },
        smoke,
    )
}

pub fn view(path: &Path) -> Result<()> {
    let doc = Document::load(path)?;
    let mesh = doc.mesh();
    export::validate(&mesh, &doc.materials)?;
    open(
        Content::View {
            mesh,
            materials: doc.materials,
            name: doc.name,
            room: false,
        },
        false,
    )
}

fn open(content: Content, smoke: bool) -> Result<()> {
    let class = wide("Vrc3dViewport");
    let title = wide("VRC-3d");
    APP.with_borrow_mut(|app| {
        *app = Some(App {
            content,
            transform: Transform::Move,
            yaw: -33.,
            pitch: 25.,
            zoom: 1.,
            drag: None,
            frame: None,
            note: String::new(),
            smoke,
        })
    });
    // State is confined to this thread. Win32 owns the window and dispatches its messages here.
    unsafe {
        let instance = GetModuleHandleW(null());
        let wc = WNDCLASSW {
            lpfnWndProc: Some(window_proc),
            hInstance: instance,
            lpszClassName: class.as_ptr(),
            hCursor: LoadCursorW(null_mut(), IDC_ARROW),
            ..Default::default()
        };
        if RegisterClassW(&wc) == 0 {
            return Err(std::io::Error::last_os_error().into());
        }
        let hwnd = CreateWindowExW(
            0,
            class.as_ptr(),
            title.as_ptr(),
            WS_OVERLAPPEDWINDOW,
            CW_USEDEFAULT,
            CW_USEDEFAULT,
            1070,
            745,
            null_mut(),
            null_mut(),
            instance,
            null(),
        );
        if hwnd.is_null() {
            return Err(std::io::Error::last_os_error().into());
        }
        ShowWindow(hwnd, SW_SHOW);
        let mut message = MSG::default();
        loop {
            match GetMessageW(&mut message, null_mut(), 0, 0) {
                -1 => return Err(std::io::Error::last_os_error().into()),
                0 => return Ok(()),
                _ => {
                    TranslateMessage(&message);
                    DispatchMessageW(&message);
                }
            }
        }
    }
}

impl App {
    fn render(&self, w: usize, h: usize) -> Frame {
        let draw = |mesh: &Mesh, materials: &[Material], room| {
            if mesh.0.is_empty() {
                return Frame {
                    width: w,
                    height: h,
                    pixels: vec![0x19212b; w * h],
                };
            }
            let camera = render::studio(mesh, self.yaw, self.pitch, self.zoom, w as f32 / h as f32);
            render::draw(mesh, materials, camera, w, h, room)
        };
        match &self.content {
            Content::View {
                mesh,
                materials,
                room,
                ..
            } => draw(mesh, materials, *room),
            Content::Edit { doc, selected, .. } => {
                let mut palette = doc.materials.clone();
                let mut mesh = Mesh::default();
                for (i, part) in doc.parts.iter().enumerate() {
                    let mut part = part.clone();
                    if i == *selected {
                        let color = palette[part.material]
                            .rgb
                            .map(|c| (u16::from(c) * 2 / 3 + 80).min(255) as u8);
                        part.material = palette.len();
                        palette.push(Material {
                            name: "selection".to_owned(),
                            rgb: color,
                            emission: 0.12,
                        });
                    }
                    mesh.0.append(&mut part.mesh().0);
                }
                draw(&mesh, &palette, false)
            }
        }
    }

    fn key(&mut self, key: u32, ctrl: bool, shift: bool) {
        if let Some((yaw, pitch)) = match key {
            0x70 => Some((0., 0.)),
            0x71 => Some((180., 0.)),
            0x72 => Some((90., 0.)),
            0x73 => Some((-90., 0.)),
            0x74 => Some((0., 90.)),
            0x75 => Some((-33., 25.)),
            _ => None,
        } {
            self.yaw = yaw;
            self.pitch = pitch;
            self.zoom = 1.;
            return;
        }
        let Content::Edit {
            doc,
            path,
            selected,
            dirty,
        } = &mut self.content
        else {
            return;
        };
        self.note.clear();
        match key {
            0x53 if ctrl => match doc.save(path) {
                Ok(()) => {
                    *dirty = false;
                    self.note = format!("Saved {}", path.display());
                }
                Err(e) => self.note = e.to_string(),
            },
            0x45 if ctrl => {
                let file = path.with_extension("obj");
                self.note = match export::obj(&file, &doc.mesh(), &doc.materials) {
                    Ok(()) => format!("Exported {} + MTL", file.display()),
                    Err(e) => e.to_string(),
                };
            }
            0x31..=0x34 if doc.parts.len() < 2000 => {
                let (shape, label) = match key {
                    0x31 => (Shape::Box, "box"),
                    0x32 => (Shape::RoundedBox, "rounded"),
                    0x33 => (Shape::Cylinder, "cylinder"),
                    _ => (Shape::Sphere, "sphere"),
                };
                let x = doc
                    .parts
                    .get(*selected)
                    .map_or(0., |p| p.position[0] + 0.65);
                doc.parts.push(Part {
                    name: format!("{label}_{}", doc.parts.len() + 1),
                    shape,
                    material: 0,
                    position: [x.clamp(-10_000., 10_000.), 0.5, 0.],
                    rotation: [0.; 3],
                    size: [1.; 3],
                });
                *selected = doc.parts.len() - 1;
                *dirty = true;
            }
            0x09 if !doc.parts.is_empty() => {
                let step = if shift { doc.parts.len() - 1 } else { 1 };
                *selected = (*selected + step) % doc.parts.len();
            }
            0x2E if !doc.parts.is_empty() => {
                doc.parts.remove(*selected);
                *selected = (*selected).min(doc.parts.len().saturating_sub(1));
                *dirty = true;
            }
            0x47 => self.transform = Transform::Move,
            0x52 => self.transform = Transform::Rotate,
            0x53 => self.transform = Transform::Scale,
            0x4D if !doc.parts.is_empty() => {
                let part = &mut doc.parts[*selected];
                part.material = (part.material + 1) % doc.materials.len();
                *dirty = true;
            }
            0x21 | 0x22 | 0x25..=0x28 if !doc.parts.is_empty() => {
                let (axis, direction) = match key {
                    0x25 => (0, -1.),
                    0x27 => (0, 1.),
                    0x21 => (1, 1.),
                    0x22 => (1, -1.),
                    0x26 => (2, 1.),
                    _ => (2, -1.),
                };
                let p = &mut doc.parts[*selected];
                let coarse = if shift { 5. } else { 1. };
                match self.transform {
                    Transform::Move => {
                        p.position[axis] =
                            (p.position[axis] + direction * coarse * 0.05).clamp(-10_000., 10_000.)
                    }
                    Transform::Rotate => {
                        p.rotation[axis] =
                            (p.rotation[axis] + direction * coarse * 5.).rem_euclid(360.)
                    }
                    Transform::Scale => {
                        p.size[axis] = (p.size[axis] + direction * coarse * 0.05).clamp(0.01, 100.)
                    }
                }
                *dirty = true;
            }
            _ => {}
        }
    }

    fn heading(&self) -> String {
        let transform = match self.transform {
            Transform::Move => "Move",
            Transform::Rotate => "Rotate",
            Transform::Scale => "Scale",
        };
        match &self.content {
            Content::View { name, .. } => format!("VRC-3d   /   {name}"),
            Content::Edit {
                doc,
                selected,
                dirty,
                ..
            } => {
                let part = doc
                    .parts
                    .get(*selected)
                    .map(|p| format!("{}  /  {}", p.name, doc.materials[p.material].name))
                    .unwrap_or_else(|| "Empty project".to_owned());
                format!(
                    "VRC-3d   /   {}{}   /   {part}   /   {transform}",
                    doc.name,
                    if *dirty { "*" } else { "" }
                )
            }
        }
    }
}

fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(Some(0)).collect()
}

unsafe extern "system" fn window_proc(hwnd: HWND, msg: u32, w: WPARAM, l: LPARAM) -> LRESULT {
    let point = ((l as i16) as i32, ((l >> 16) as i16) as i32);
    // Calls that can synchronously dispatch another message run outside the state borrow.
    unsafe {
        match msg {
            WM_PAINT => {
                let mut paint = PAINTSTRUCT::default();
                let hdc = BeginPaint(hwnd, &mut paint);
                let mut rect = RECT::default();
                GetClientRect(hwnd, &mut rect);
                let smoke = APP.with_borrow_mut(|state| {
                    let Some(app) = state else {
                        return false;
                    };
                    paint_window(app, hdc, rect);
                    app.smoke
                });
                EndPaint(hwnd, &paint);
                if smoke {
                    PostMessageW(hwnd, WM_CLOSE, 0, 0);
                }
            }
            WM_SIZE => {
                InvalidateRect(hwnd, null(), 0);
            }
            WM_LBUTTONDOWN => {
                APP.with_borrow_mut(|app| {
                    if let Some(a) = app {
                        a.drag = Some(point);
                    }
                });
                SetCapture(hwnd);
            }
            WM_LBUTTONUP | WM_CAPTURECHANGED => {
                APP.with_borrow_mut(|app| {
                    if let Some(a) = app {
                        a.drag = None;
                    }
                });
                if msg == WM_LBUTTONUP {
                    ReleaseCapture();
                }
            }
            WM_MOUSEMOVE => APP.with_borrow_mut(|app| {
                if let Some(a) = app
                    && let Some((x, y)) = a.drag
                    && (x, y) != point
                {
                    a.drag = Some(point);
                    a.yaw = (a.yaw + (point.0 - x) as f32 * 0.45).rem_euclid(360.);
                    a.pitch = (a.pitch + (point.1 - y) as f32 * 0.45).clamp(-89., 89.);
                    a.frame = None;
                    InvalidateRect(hwnd, null(), 0);
                }
            }),
            WM_MOUSEWHEEL | WM_KEYDOWN => {
                APP.with_borrow_mut(|app| {
                    if let Some(a) = app {
                        if msg == WM_MOUSEWHEEL {
                            a.zoom = (a.zoom * 1.12f32.powf(((w >> 16) as i16 as f32) / 120.))
                                .clamp(0.24, 6.);
                        } else {
                            a.key(
                                w as u32,
                                GetKeyState(VK_CONTROL as i32) < 0,
                                GetKeyState(VK_SHIFT as i32) < 0,
                            );
                        }
                        a.frame = None;
                    }
                });
                InvalidateRect(hwnd, null(), 0);
            }
            WM_CLOSE => {
                let dirty = APP.with_borrow(|state| {
                    matches!(
                        state.as_ref().map(|a| &a.content),
                        Some(Content::Edit { dirty: true, .. })
                    )
                });
                if dirty {
                    let choice = MessageBoxW(
                        hwnd,
                        wide("Save your changes before closing?").as_ptr(),
                        wide("VRC-3d").as_ptr(),
                        MB_YESNOCANCEL | MB_ICONQUESTION,
                    );
                    if choice == IDYES {
                        let saved = APP.with_borrow_mut(|state| {
                            let Some(a) = state else {
                                return false;
                            };
                            a.key(0x53, true, false);
                            matches!(&a.content, Content::Edit { dirty: false, .. })
                        });
                        if !saved {
                            InvalidateRect(hwnd, null(), 0);
                            return 0;
                        }
                    } else if choice != IDNO {
                        return 0;
                    }
                }
                DestroyWindow(hwnd);
            }
            WM_DESTROY => PostQuitMessage(0),
            _ => return DefWindowProcW(hwnd, msg, w, l),
        }
    }
    0
}

// hdc is borrowed from the active paint message and all GDI handles stay on its thread.
unsafe fn paint_window(app: &mut App, hdc: HDC, rect: RECT) {
    let width = rect.right.max(1);
    let height = (rect.bottom - 89).max(1);
    let factor = (1100. / width.max(height) as f32).min(1.);
    let rw = (width as f32 * factor).max(1.) as usize;
    let rh = (height as f32 * factor).max(1.) as usize;
    if app
        .frame
        .as_ref()
        .is_none_or(|f| f.width != rw || f.height != rh)
    {
        app.frame = Some(app.render(rw, rh));
    }
    let title_bar = RECT {
        left: 0,
        top: 0,
        right: width,
        bottom: 35,
    };
    let help_bar = RECT {
        left: 0,
        top: 35 + height,
        right: width,
        bottom: rect.bottom,
    };
    let edit = matches!(app.content, Content::Edit { .. });
    let help = if edit {
        "1–4 Add   Tab Select   Del Remove   G/R/S Transform   Arrows / PgUp PgDn Adjust   M Material   Ctrl+S Save   Ctrl+E Export"
    } else {
        "Drag Orbit   Wheel Zoom   F1–F5 Front / Back / Left / Right / Top   F6 Orbit view"
    };
    let note = if !app.note.is_empty() {
        &app.note
    } else if edit {
        "Drag Orbit   Wheel Zoom   F1–F6 Views   Shift Larger step"
    } else {
        ""
    };
    unsafe {
        if let Some(frame) = &app.frame {
            let mut info = BITMAPINFO::default();
            info.bmiHeader.biSize = std::mem::size_of::<BITMAPINFOHEADER>() as u32;
            info.bmiHeader.biWidth = rw as i32;
            info.bmiHeader.biHeight = -(rh as i32);
            info.bmiHeader.biPlanes = 1;
            info.bmiHeader.biBitCount = 32;
            StretchDIBits(
                hdc,
                0,
                35,
                width,
                height,
                0,
                0,
                rw as i32,
                rh as i32,
                frame.pixels.as_ptr().cast(),
                &info,
                DIB_RGB_COLORS,
                SRCCOPY,
            );
        }
        let brush = CreateSolidBrush(0x29201a);
        FillRect(hdc, &title_bar, brush);
        FillRect(hdc, &help_bar, brush);
        DeleteObject(brush);
        SetBkMode(hdc, TRANSPARENT as i32);
        SetTextColor(hdc, 0xefe6df);
        for (y, string) in [
            (10, app.heading().as_str()),
            (42 + height, help),
            (62 + height, note),
        ] {
            let string = wide(string);
            TextOutW(hdc, 12, y, string.as_ptr(), string.len() as i32 - 1);
        }
    }
}
