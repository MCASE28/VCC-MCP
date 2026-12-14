use std::{env, path::Path, process::ExitCode};

mod document;
mod export;
pub mod mesh;
pub mod render;
#[cfg(windows)]
mod viewer;

type Result<T> = std::result::Result<T, Box<dyn std::error::Error>>;

const HELP: &str = "VRC-3d
  vrc-3d new <project.json>
  vrc-3d edit [project.json]
  vrc-3d view <project.json>
  vrc-3d preview <project.json> <image.png>
  vrc-3d export <project.json> <model.obj | model.vrcmesh>";

fn main() -> ExitCode {
    match run() {
        Ok(()) => ExitCode::SUCCESS,
        Err(error) => {
            eprintln!("vrc-3d: {error}");
            ExitCode::FAILURE
        }
    }
}

fn run() -> Result<()> {
    let args: Vec<String> = env::args().skip(1).collect();
    match args
        .iter()
        .map(String::as_str)
        .collect::<Vec<_>>()
        .as_slice()
    {
        ["new", file] => document::Document::new().save(Path::new(file))?,
        ["preview", file, image] => {
            let doc = document::Document::load(Path::new(file))?;
            let mesh = doc.mesh();
            export::validate(&mesh, &doc.materials)?;
            let camera = render::studio(&mesh, 35., 25., 1., 1000. / 750.);
            render::draw(&mesh, &doc.materials, camera, 1000, 750, false).save(Path::new(image))?;
        }
        ["export", file, output] => {
            let doc = document::Document::load(Path::new(file))?;
            let path = Path::new(output);
            match path.extension().and_then(|s| s.to_str()) {
                Some("obj") => export::obj(path, &doc.mesh(), &doc.materials)?,
                Some("vrcmesh") => export::unity_mesh(path, &doc.mesh(), &doc.materials)?,
                _ => return Err("Use an .obj or .vrcmesh extension".into()),
            }
        }
        #[cfg(windows)]
        [] | ["edit"] => viewer::edit(Path::new("untitled.vrc3d.json"), false)?,
        #[cfg(windows)]
        ["edit", file] => viewer::edit(Path::new(file), false)?,
        #[cfg(windows)]
        ["view", file] => viewer::view(Path::new(file))?,
        #[cfg(windows)]
        ["--smoke-window", file] => viewer::edit(Path::new(file), true)?,
        ["--help"] | ["-h"] => println!("{HELP}"),
        #[cfg(not(windows))]
        [] => println!("{HELP}"),
        _ => return Err(format!("Invalid command\n{HELP}").into()),
    }
    Ok(())
}
