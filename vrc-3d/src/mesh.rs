use std::f32::consts::TAU;
use std::ops::{Add, Div, Mul, Neg, Sub};

#[derive(Clone, Copy, Debug, Default)]
pub struct V(pub f32, pub f32, pub f32);

pub const X: V = V(1., 0., 0.);
pub const Y: V = V(0., 1., 0.);
pub const Z: V = V(0., 0., 1.);

impl V {
    pub fn dot(self, b: Self) -> f32 {
        self.0 * b.0 + self.1 * b.1 + self.2 * b.2
    }
    pub fn cross(self, b: Self) -> Self {
        Self(
            self.1 * b.2 - self.2 * b.1,
            self.2 * b.0 - self.0 * b.2,
            self.0 * b.1 - self.1 * b.0,
        )
    }
    pub fn len(self) -> f32 {
        self.dot(self).sqrt()
    }
    pub fn unit(self) -> Self {
        self / self.len()
    }
    pub fn array(self) -> [f32; 3] {
        [self.0, self.1, self.2]
    }
    pub fn scale(self, b: Self) -> Self {
        V(self.0 * b.0, self.1 * b.1, self.2 * b.2)
    }
    pub fn rotate(self, degrees: Self) -> Self {
        let (sx, cx) = degrees.0.to_radians().sin_cos();
        let (sy, cy) = degrees.1.to_radians().sin_cos();
        let (sz, cz) = degrees.2.to_radians().sin_cos();
        let V(x, y, z) = V(self.0, cx * self.1 - sx * self.2, sx * self.1 + cx * self.2);
        let (x, z) = (cy * x + sy * z, -sy * x + cy * z);
        V(cz * x - sz * y, sz * x + cz * y, z)
    }
}

impl From<[f32; 3]> for V {
    fn from([x, y, z]: [f32; 3]) -> Self {
        Self(x, y, z)
    }
}
impl Add for V {
    type Output = V;
    fn add(self, b: V) -> V {
        V(self.0 + b.0, self.1 + b.1, self.2 + b.2)
    }
}
impl Sub for V {
    type Output = V;
    fn sub(self, b: V) -> V {
        self + -b
    }
}
impl Neg for V {
    type Output = V;
    fn neg(self) -> V {
        V(-self.0, -self.1, -self.2)
    }
}
impl Mul<f32> for V {
    type Output = V;
    fn mul(self, b: f32) -> V {
        V(self.0 * b, self.1 * b, self.2 * b)
    }
}
impl Div<f32> for V {
    type Output = V;
    fn div(self, b: f32) -> V {
        V(self.0 / b, self.1 / b, self.2 / b)
    }
}

#[derive(Clone, Copy)]
pub struct Vertex {
    pub p: V,
    pub n: V,
    pub uv: [f32; 2],
}

#[derive(Clone, Copy)]
pub struct Face(pub [Vertex; 3], pub usize);

#[derive(Default)]
pub struct Mesh(pub Vec<Face>);

impl Mesh {
    // Sample a curved sheet with continuous UVs and split normals on its reverse.
    pub fn fabric(
        &mut self,
        columns: usize,
        rows: usize,
        mat: usize,
        sample: impl Fn(f32, f32) -> V,
    ) {
        let start = self.0.len();
        for j in 0..rows {
            for i in 0..columns {
                let uv = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                    .map(|(x, y)| [x as f32 / columns as f32, y as f32 / rows as f32]);
                self.uv_quad(uv.map(|[u, v]| sample(u, v)), uv, mat);
            }
        }
        self.smooth_normals_from(start);
        for i in start..self.0.len() {
            let mut back = self.0[i].0;
            back.reverse();
            for v in &mut back {
                v.n = -v.n;
            }
            self.0.push(Face(back, mat));
        }
    }

    pub fn smooth_normals_from(&mut self, first_face: usize) {
        let mut normals = std::collections::HashMap::<[u32; 3], V>::new();
        let key = |v: V| v.array().map(|f| if f == 0. { 0 } else { f.to_bits() });
        let faces = &mut self.0[first_face..];
        for Face([a, b, c], _) in faces.iter() {
            let normal = (b.p - a.p).cross(c.p - a.p).unit();
            for (center, left, right) in [(a, b, c), (b, c, a), (c, a, b)] {
                let angle = (left.p - center.p)
                    .unit()
                    .dot((right.p - center.p).unit())
                    .clamp(-1., 1.)
                    .acos();
                let sum = normals.entry(key(center.p)).or_default();
                *sum = *sum + normal * angle;
            }
        }
        for Face(vertices, _) in faces {
            for vertex in vertices {
                let normal = normals[&key(vertex.p)].unit();
                if normal.dot(vertex.n) > 0.15 {
                    vertex.n = normal;
                }
            }
        }
    }

    pub fn bounds(&self) -> (V, V) {
        let mut min = V(f32::INFINITY, f32::INFINITY, f32::INFINITY);
        let mut max = -min;
        for v in self.0.iter().flat_map(|face| face.0) {
            min = V(min.0.min(v.p.0), min.1.min(v.p.1), min.2.min(v.p.2));
            max = V(max.0.max(v.p.0), max.1.max(v.p.1), max.2.max(v.p.2));
        }
        (min, max)
    }

    pub fn transform(&mut self, offset: V, rotation: V, scale: V) {
        let inverse = V(scale.0.recip(), scale.1.recip(), scale.2.recip());
        for Face(vertices, _) in &mut self.0 {
            for v in vertices {
                v.p = v.p.scale(scale).rotate(rotation) + offset;
                v.n = v.n.scale(inverse).rotate(rotation).unit();
            }
        }
    }

    pub fn flat(&mut self, points: [V; 3], mat: usize) {
        self.flat_uv(points, [[0., 0.], [1., 0.], [1., 1.]], mat);
    }

    fn flat_uv(&mut self, [a, b, c]: [V; 3], uv: [[f32; 2]; 3], mat: usize) {
        let n = (b - a).cross(c - a);
        if n.len() > 1e-9 {
            let n = n.unit();
            self.0.push(Face(
                [
                    Vertex { p: a, n, uv: uv[0] },
                    Vertex { p: b, n, uv: uv[1] },
                    Vertex { p: c, n, uv: uv[2] },
                ],
                mat,
            ));
        }
    }

    pub fn quad(&mut self, [a, b, c, d]: [V; 4], mat: usize) {
        self.flat_uv([a, b, c], [[0., 0.], [1., 0.], [1., 1.]], mat);
        self.flat_uv([a, c, d], [[0., 0.], [1., 1.], [0., 1.]], mat);
    }

    pub fn uv_quad(&mut self, [a, b, c, d]: [V; 4], [u, v, w, x]: [[f32; 2]; 4], mat: usize) {
        self.flat_uv([a, b, c], [u, v, w], mat);
        self.flat_uv([a, c, d], [u, w, x], mat);
    }

    // Rings wind counterclockwise when viewed from above.
    pub fn rings(&mut self, rings: &[Vec<V>], mat: usize) {
        let count = rings[0].len();
        for pair in rings.windows(2) {
            for i in 0..count {
                let j = (i + 1) % count;
                self.quad([pair[0][j], pair[1][j], pair[1][i], pair[0][i]], mat);
            }
        }
        let top = rings.last().unwrap();
        for i in 1..count - 1 {
            self.flat([rings[0][0], rings[0][i + 1], rings[0][i]], mat);
            self.flat([top[0], top[i], top[i + 1]], mat);
        }
    }

    pub fn block(&mut self, center: V, size: V, mat: usize) {
        self.oriented_box(center, size, [X, Y, Z], mat);
    }

    pub fn oriented_box(&mut self, center: V, size: V, axes: [V; 3], mat: usize) {
        let [x, y, z] = [
            axes[0] * (size.0 / 2.),
            axes[1] * (size.1 / 2.),
            axes[2] * (size.2 / 2.),
        ];
        let [a, b, c, d, e, f, g, h] = [
            center - x - y - z,
            center + x - y - z,
            center + x + y - z,
            center - x + y - z,
            center - x - y + z,
            center + x - y + z,
            center + x + y + z,
            center - x + y + z,
        ];
        for face in [
            [a, d, c, b],
            [e, f, g, h],
            [a, e, h, d],
            [b, c, g, f],
            [a, b, f, e],
            [d, h, g, c],
        ] {
            self.quad(face, mat);
        }
    }

    pub fn beam(&mut self, from: V, to: V, width: f32, depth: f32, mat: usize) {
        let span = to - from;
        let axis = span.unit();
        let hint = if axis.dot(Z).abs() < 0.95 { Z } else { X };
        let side = axis.cross(hint).unit();
        self.oriented_box(
            (from + to) / 2.,
            V(width, span.len(), depth),
            [side, axis, side.cross(axis)],
            mat,
        );
    }

    pub fn round_block(&mut self, center: V, size: V, radius: f32, bevel: f32, mat: usize) {
        let mut rings = Vec::new();
        for (y, inset) in [
            (-size.1 / 2., bevel),
            (-size.1 / 2. + bevel, 0.),
            (size.1 / 2. - bevel, 0.),
            (size.1 / 2., bevel),
        ] {
            let r = (radius - inset).max(0.002);
            rings.push(
                outline(size.0 / 2. - inset, size.2 / 2. - inset, r, 5)
                    .into_iter()
                    .map(|p| center + p + Y * y)
                    .collect(),
            );
        }
        self.rings(&rings, mat);
    }

    pub fn cylinder(&mut self, from: V, to: V, radius: f32, top: f32, sides: usize, mat: usize) {
        let up = (to - from).unit();
        let tangent = up.cross(if up.dot(Z).abs() < 0.95 { Z } else { X }).unit();
        let bitangent = tangent.cross(up);
        let ring = |center, r, i| {
            let (s, c) = (i as f32 * TAU / sides as f32).sin_cos();
            center + (tangent * c - bitangent * s) * r
        };
        let bottom = (0..sides).map(|i| ring(from, radius, i)).collect();
        let top = (0..sides).map(|i| ring(to, top, i)).collect();
        self.rings(&[bottom, top], mat);
    }

    pub fn ellipsoid(&mut self, center: V, radii: V, detail: [usize; 2], mat: usize) {
        let [sides, rows] = detail;
        let vertex = |col, row| {
            let u = col as f32 / sides as f32;
            let v = row as f32 / rows as f32;
            let (s, c) = (TAU * u).sin_cos();
            let (lat, h) = (std::f32::consts::PI * v).sin_cos();
            let direction = V(c * lat, h, -s * lat);
            Vertex {
                p: center + direction.scale(radii),
                n: direction
                    .scale(V(1. / radii.0, 1. / radii.1, 1. / radii.2))
                    .unit(),
                uv: [u, 1. - v],
            }
        };
        for row in 0..rows {
            for col in 0..sides {
                let [a, b, c, d] = [
                    vertex(col, row),
                    vertex(col + 1, row),
                    vertex(col + 1, row + 1),
                    vertex(col, row + 1),
                ];
                if row > 0 {
                    self.0.push(Face([a, d, b], mat));
                }
                if row + 1 < rows {
                    self.0.push(Face([b, d, c], mat));
                }
            }
        }
    }
}

pub fn outline(hx: f32, hz: f32, radius: f32, steps: usize) -> Vec<V> {
    let mut points = Vec::with_capacity(4 * steps);
    for corner in 0..4 {
        let mid = (corner as f32 + 0.5) * TAU / 4.;
        let x = mid.cos().signum() * (hx - radius);
        let z = -mid.sin().signum() * (hz - radius);
        for j in 0..steps {
            let angle = (corner as f32 + j as f32 / (steps - 1) as f32) * TAU / 4.;
            points.push(V(x + radius * angle.cos(), 0., z - radius * angle.sin()));
        }
    }
    points
}
