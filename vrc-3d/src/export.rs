use crate::{
    Result,
    document::Material,
    mesh::{Mesh, Vertex},
};
use std::{
    collections::{BTreeMap, HashMap},
    fs::File,
    io::{BufWriter, Write},
    path::Path,
};

pub fn validate(mesh: &Mesh, materials: &[Material]) -> Result<()> {
    if mesh.0.is_empty() {
        return Err("The model contains no faces".into());
    }
    for (i, face) in mesh.0.iter().enumerate() {
        let [a, b, c] = face.0;
        let normal = (b.p - a.p).cross(c.p - a.p);
        if face.1 >= materials.len()
            || normal.len() <= 1e-9
            || [a, b, c].iter().any(|v| {
                !v.p.array()
                    .iter()
                    .chain(&v.n.array())
                    .chain(&v.uv)
                    .all(|n| n.is_finite())
                    || (v.n.len() - 1.).abs() > 0.001
            })
            || normal.dot(a.n + b.n + c.n) <= 0.
        {
            return Err(format!("Invalid triangle {i}").into());
        }
    }
    Ok(())
}

type Submeshes = BTreeMap<usize, Vec<u32>>;

fn indexed(mesh: &Mesh) -> (Vec<Vertex>, Submeshes) {
    let mut vertices = Vec::new();
    let mut ids = HashMap::new();
    let mut groups = BTreeMap::<usize, Vec<u32>>::new();
    for face in &mesh.0 {
        let output = groups.entry(face.1).or_default();
        for v in face.0 {
            let [x, y, z] = v.p.array();
            let [nx, ny, nz] = v.n.array();
            let key = [x, y, z, nx, ny, nz, v.uv[0], v.uv[1]]
                .map(|f| if f == 0. { 0 } else { f.to_bits() });
            let id = *ids.entry(key).or_insert_with(|| {
                let id = vertices.len() as u32;
                vertices.push(v);
                id
            });
            output.push(id);
        }
    }
    (vertices, groups)
}

pub fn obj(path: &Path, mesh: &Mesh, materials: &[Material]) -> Result<()> {
    validate(mesh, materials)?;
    let (verts, groups) = indexed(mesh);
    let mtl_path = path.with_extension("mtl");
    let mut mtl = BufWriter::new(File::create(&mtl_path)?);
    let mut obj = BufWriter::new(File::create(path)?);
    let mtl_name = mtl_path
        .file_name()
        .ok_or("Missing material filename")?
        .to_string_lossy();
    if mtl_name.contains(['\r', '\n']) {
        return Err("Invalid material filename".into());
    }
    writeln!(obj, "# vrc-3d • metres • Y up\nmtllib {mtl_name}")?;
    for v in &verts {
        writeln!(obj, "v {:.7} {:.7} {:.7}", v.p.0, v.p.1, v.p.2)?;
    }
    for v in &verts {
        writeln!(obj, "vt {:.7} {:.7}", v.uv[0], v.uv[1])?;
    }
    for v in &verts {
        writeln!(obj, "vn {:.7} {:.7} {:.7}", v.n.0, v.n.1, v.n.2)?;
    }
    for (material, indices) in groups {
        let mat = &materials[material];
        let [r, g, b] = mat.rgb.map(|c| f32::from(c) / 255.);
        let e = mat.emission;
        writeln!(
            mtl,
            "newmtl {}\nKd {r:.5} {g:.5} {b:.5}\nKe {:.5} {:.5} {:.5}\nNs 14\nillum 2\n",
            mat.name,
            r * e,
            g * e,
            b * e
        )?;
        writeln!(obj, "usemtl {}", mat.name)?;
        for face in indices.chunks_exact(3) {
            let [a, b, c] = [face[0] + 1, face[1] + 1, face[2] + 1];
            writeln!(obj, "f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}")?;
        }
    }
    mtl.flush()?;
    obj.flush()?;
    Ok(())
}

pub fn unity_mesh(path: &Path, mesh: &Mesh, materials: &[Material]) -> Result<()> {
    validate(mesh, materials)?;
    let (vertices, groups) = indexed(mesh);
    let mut out = BufWriter::new(File::create(path)?);
    let write_u32 =
        |out: &mut BufWriter<File>, value: usize| out.write_all(&(value as u32).to_le_bytes());
    out.write_all(b"VRC3D001")?;
    write_u32(&mut out, vertices.len())?;
    write_u32(&mut out, groups.len())?;
    for v in vertices {
        for value in v.p.array().into_iter().chain(v.n.array()).chain(v.uv) {
            out.write_all(&value.to_le_bytes())?;
        }
    }
    for (material, indices) in groups {
        let mat = &materials[material];
        write_u32(&mut out, mat.name.len())?;
        out.write_all(mat.name.as_bytes())?;
        out.write_all(&mat.rgb)?;
        out.write_all(&mat.emission.to_le_bytes())?;
        write_u32(&mut out, indices.len())?;
        for index in indices {
            out.write_all(&index.to_le_bytes())?;
        }
    }
    out.flush()?;
    Ok(())
}
