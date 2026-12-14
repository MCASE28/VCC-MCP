use crate::{
    Result,
    mesh::{Mesh, V},
};
use serde::{Deserialize, Serialize};
use std::{collections::BTreeSet, fs, path::Path};

#[derive(Clone, Serialize, Deserialize)]
pub struct Material {
    pub name: String,
    pub rgb: [u8; 3],
    #[serde(default)]
    pub emission: f32,
}

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "snake_case")]
pub enum Shape {
    Box,
    RoundedBox,
    Cylinder,
    Sphere,
}

#[derive(Clone, Serialize, Deserialize)]
pub struct Part {
    pub name: String,
    pub shape: Shape,
    pub material: usize,
    pub position: [f32; 3],
    pub rotation: [f32; 3],
    pub size: [f32; 3],
}

#[derive(Serialize, Deserialize)]
pub struct Document {
    pub name: String,
    pub materials: Vec<Material>,
    pub parts: Vec<Part>,
}

impl Document {
    pub fn new() -> Self {
        Self {
            name: "untitled".into(),
            materials: vec![
                Material {
                    name: "walnut".into(),
                    rgb: [115, 67, 42],
                    emission: 0.,
                },
                Material {
                    name: "linen".into(),
                    rgb: [220, 185, 152],
                    emission: 0.,
                },
                Material {
                    name: "cranberry".into(),
                    rgb: [136, 37, 48],
                    emission: 0.,
                },
                Material {
                    name: "brass".into(),
                    rgb: [207, 151, 63],
                    emission: 0.,
                },
            ],
            parts: vec![Part {
                name: "rounded_box".into(),
                shape: Shape::RoundedBox,
                material: 0,
                position: [0., 0.5, 0.],
                rotation: [0.; 3],
                size: [1.; 3],
            }],
        }
    }

    pub fn load(path: &Path) -> Result<Self> {
        let doc: Self = serde_json::from_reader(fs::File::open(path)?)?;
        doc.validate()?;
        Ok(doc)
    }

    pub fn save(&self, path: &Path) -> Result<()> {
        self.validate()?;
        let mut json = serde_json::to_vec_pretty(self)?;
        json.push(b'\n');
        fs::write(path, json)?;
        Ok(())
    }

    fn validate(&self) -> Result<()> {
        let identifier = |s: &str| {
            !s.is_empty()
                && s.len() <= 80
                && s.bytes()
                    .all(|b| b.is_ascii_alphanumeric() || b == b'_' || b == b'-')
        };
        if !identifier(&self.name)
            || self.materials.is_empty()
            || self.materials.len() > 256
            || self.parts.len() > 2000
        {
            return Err("Invalid project name, material count or part count".into());
        }
        let mut names = BTreeSet::new();
        for m in &self.materials {
            if !identifier(&m.name) || !names.insert(&m.name) || !(0. ..=8.).contains(&m.emission) {
                return Err(format!("Invalid or duplicate material: {}", m.name).into());
            }
        }
        for p in &self.parts {
            if !identifier(&p.name)
                || p.material >= self.materials.len()
                || p.size.iter().any(|v| !(0.01..=100.).contains(v))
                || p.position
                    .iter()
                    .chain(&p.rotation)
                    .any(|v| !v.is_finite() || v.abs() > 10_000.)
            {
                return Err(format!("Invalid part: {}", p.name).into());
            }
        }
        Ok(())
    }

    pub fn mesh(&self) -> Mesh {
        Mesh(self.parts.iter().flat_map(|p| p.mesh().0).collect())
    }
}

impl Part {
    pub fn mesh(&self) -> Mesh {
        use crate::mesh::Y;
        let mut mesh = Mesh::default();
        match self.shape {
            Shape::Box => mesh.block(V::default(), V(1., 1., 1.), self.material),
            Shape::RoundedBox => {
                mesh.round_block(V::default(), V(1., 1., 1.), 0.16, 0.075, self.material)
            }
            Shape::Cylinder => mesh.cylinder(-Y / 2., Y / 2., 0.5, 0.5, 24, self.material),
            Shape::Sphere => {
                mesh.ellipsoid(V::default(), V(0.5, 0.5, 0.5), [24, 14], self.material)
            }
        }
        mesh.transform(self.position.into(), self.rotation.into(), self.size.into());
        mesh
    }
}
