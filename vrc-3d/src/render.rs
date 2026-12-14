use crate::{
    Result,
    document::Material,
    mesh::{Face, Mesh, V, Y, Z},
};
use std::{fs::File, path::Path};

#[derive(Clone, Copy)]
pub enum Lens {
    Perspective(f32),
    Orthographic(f32),
}

#[derive(Clone, Copy)]
pub struct Camera {
    pub eye: V,
    pub target: V,
    pub lens: Lens,
}

fn basis(forward: V) -> (V, V) {
    let reference = if forward.dot(Y).abs() > 0.995 { Z } else { Y };
    let right = reference.cross(forward).unit();
    (right, forward.cross(right))
}

#[derive(Clone, Copy)]
struct Sample {
    x: f32,
    y: f32,
    z: f32,
    color: V,
}

impl Sample {
    fn near(self, other: Self) -> Self {
        let t = (0.05 - self.z) / (other.z - self.z);
        Self {
            x: self.x + (other.x - self.x) * t,
            y: self.y + (other.y - self.y) * t,
            z: 0.05,
            color: self.color + (other.color - self.color) * t,
        }
    }
}

pub struct Frame {
    pub width: usize,
    pub height: usize,
    pub pixels: Vec<u32>,
}

impl Frame {
    pub fn save(&self, path: &Path) -> Result<()> {
        let mut encoder =
            png::Encoder::new(File::create(path)?, self.width as u32, self.height as u32);
        encoder.set_color(png::ColorType::Rgb);
        encoder.set_depth(png::BitDepth::Eight);
        let bytes: Vec<u8> = self
            .pixels
            .iter()
            .flat_map(|p| [(*p >> 16) as u8, (*p >> 8) as u8, *p as u8])
            .collect();
        encoder.write_header()?.write_image_data(&bytes)?;
        Ok(())
    }
}

pub fn draw(
    mesh: &Mesh,
    materials: &[Material],
    camera: Camera,
    width: usize,
    height: usize,
    warm: bool,
) -> Frame {
    let forward = (camera.target - camera.eye).unit();
    let (right, up) = basis(forward);
    let half_height = height as f32 / 2.;
    let half_width = width as f32 / 2.;
    let perspective = matches!(camera.lens, Lens::Perspective(_));
    let focal = match camera.lens {
        Lens::Orthographic(span) => height as f32 / span,
        Lens::Perspective(angle) => half_height / (angle * 0.5).to_radians().tan(),
    };
    let mut depth = vec![f32::INFINITY; width * height];
    let mut pixels = vec![0; width * height];
    for row in 0..height {
        let shade = ((1. - row as f32 / height as f32) * 12.) as u32;
        pixels[row * width..(row + 1) * width].fill(0x171d27 + shade * 0x010101);
    }
    let key = V(-0.48, 0.81, -0.31).unit();
    let fill = V(0.44, 0.31, 0.82).unit();
    for &Face(vertices, mat) in &mesh.0 {
        let [a, b, c] = vertices;
        let face_normal = (b.p - a.p).cross(c.p - a.p);
        let to_camera = if perspective {
            camera.eye - a.p
        } else {
            -forward
        };
        if face_normal.dot(to_camera) <= 0. {
            continue;
        }
        let m = &materials[mat];
        let base = V(m.rgb[0] as f32, m.rgb[1] as f32, m.rgb[2] as f32);
        let samples = vertices.map(|v| {
            let d = v.p - camera.eye;
            let shade = 0.53 + 0.39 * v.n.dot(key).max(0.) + 0.26 * v.n.dot(fill).max(0.);
            let mut light = V(shade, shade, shade);
            if warm {
                for (p, strength) in [
                    (V(-4.04, 0.93, 2.46), 1.75),
                    (V(-1.38, 3.69, -0.72), 0.62),
                    (V(1.85, 3.45, 1.51), 0.71),
                    (V(0.10, 1.20, -0.16), 0.29),
                ] {
                    let vec = p - v.p;
                    let distance = vec.len().max(0.02);
                    let amount = (v.n.dot(vec / distance).max(0.) * strength
                        / (0.5 + distance * distance))
                        .min(0.43);
                    light = light + V(1., 0.69, 0.40) * amount;
                }
            }
            Sample {
                x: d.dot(right),
                y: d.dot(up),
                z: d.dot(forward),
                color: base.scale(light + V(1., 1., 1.) * m.emission),
            }
        });
        let mut clipped = [samples[0]; 4];
        let mut count = 0;
        for i in 0..3 {
            let a = samples[i];
            let b = samples[(i + 1) % 3];
            if a.z >= 0.05 {
                clipped[count] = a;
                count += 1;
            }
            if (a.z >= 0.05) != (b.z >= 0.05) {
                clipped[count] = a.near(b);
                count += 1;
            }
        }
        for i in 1..count.saturating_sub(1) {
            let screen = [clipped[0], clipped[i], clipped[i + 1]].map(|p| {
                let divisor = if perspective { p.z } else { 1. };
                Sample {
                    x: half_width + p.x * focal / divisor,
                    y: half_height - p.y * focal / divisor,
                    z: p.z,
                    color: p.color,
                }
            });
            raster(
                screen,
                &mut pixels,
                &mut depth,
                [width, height],
                perspective,
            );
        }
    }
    Frame {
        width,
        height,
        pixels,
    }
}

fn raster(
    [a, b, c]: [Sample; 3],
    pixels: &mut [u32],
    depth: &mut [f32],
    [w, h]: [usize; 2],
    perspective: bool,
) {
    let edge =
        |p: Sample, q: Sample, x: f32, y: f32| (q.x - p.x) * (y - p.y) - (q.y - p.y) * (x - p.x);
    let area = edge(a, b, c.x, c.y);
    if area.abs() < 0.0001 {
        return;
    }
    let min_x = a.x.min(b.x).min(c.x).floor().max(0.) as usize;
    let max_x = a.x.max(b.x).max(c.x).ceil().min(w as f32).max(0.) as usize;
    let min_y = a.y.min(b.y).min(c.y).floor().max(0.) as usize;
    let max_y = a.y.max(b.y).max(c.y).ceil().min(h as f32).max(0.) as usize;
    for y in min_y..max_y {
        let py = y as f32 + 0.5;
        for x in min_x..max_x {
            let px = x as f32 + 0.5;
            let wa = edge(b, c, px, py) / area;
            let wb = edge(c, a, px, py) / area;
            let wc = 1. - wa - wb;
            if wa < -0.00001 || wb < -0.00001 || wc < -0.00001 {
                continue;
            }
            let (z, color) = if perspective {
                let wa = wa / a.z;
                let wb = wb / b.z;
                let wc = wc / c.z;
                let z = 1. / (wa + wb + wc);
                (z, (a.color * wa + b.color * wb + c.color * wc) * z)
            } else {
                (
                    a.z * wa + b.z * wb + c.z * wc,
                    a.color * wa + b.color * wb + c.color * wc,
                )
            };
            let index = y * w + x;
            if z >= depth[index] {
                continue;
            }
            depth[index] = z;
            let [r, g, b] = color.array().map(|c| c.clamp(0., 255.) as u32);
            pixels[index] = (r << 16) | (g << 8) | b;
        }
    }
}

pub fn studio(mesh: &Mesh, yaw: f32, pitch: f32, zoom: f32, aspect: f32) -> Camera {
    let (min, max) = mesh.bounds();
    let center = (min + max) / 2.;
    let range = (max - min).len().max(0.1);
    let direction = V(0., 0., -1.).rotate(V(pitch, yaw, 0.));
    let (right, up) = basis(-direction);
    let size = max - min;
    let span = |axis: V| size.dot(V(axis.0.abs(), axis.1.abs(), axis.2.abs()));
    let view_height = span(up).max(span(right) / aspect).max(0.1);
    Camera {
        eye: center + direction * range * 2.,
        target: center,
        lens: Lens::Orthographic(view_height * 1.12 / zoom),
    }
}
