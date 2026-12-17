use std::{fs, path::Path, time::Instant, panic::{catch_unwind, AssertUnwindSafe}};
use vtracer::{ColorImage, Config, Clustering, Hierarchical, FitMode};

fn ms(t: Instant) -> f64 { t.elapsed().as_secs_f64() * 1000.0 }
fn main() {
    let args: Vec<String> = std::env::args().collect();
    if args[1] == "--startup" { return; }
    let root = Path::new(&args[1]);
    let build = root.join(".build");
    let output = root.join("results/rust");
    fs::create_dir_all(&output).unwrap();
    let jobs = fs::read_to_string(build.join("jobs.tsv")).unwrap();
    let warm: i32 = args[2].parse().unwrap();
    let repeat: i32 = args[3].parse().unwrap();
    let mut log = String::from("id\trep\tdecode_ms\tbuild_ms\ttrace_ms\twrite_ms\tsegment_ms\tfinish_ms\tstatus\n");
    for line in jobs.lines().skip(1) {
        let f: Vec<_> = line.split('\t').collect();
        let result = catch_unwind(AssertUnwindSafe(|| -> Result<(), String> {
            let t = Instant::now();
            let w: usize = f[2].parse().unwrap();
            let h: usize = f[3].parse().unwrap();
            let pixels = fs::read(build.join("inputs").join(format!("{}.rgba", f[1]))).unwrap();
            assert_eq!(pixels.len(), w*h*4);
            let image = ColorImage { pixels, width: w, height: h };
            let decode = ms(t);
            let t = Instant::now();
            let mut cfg = Config::default();
            cfg.clustering = match f[4] { "bw" => Clustering::Binary, "water" => Clustering::Watershed, _ => Clustering::ColorCluster };
            cfg.hierarchical = if f[5] == "cutout" { Hierarchical::Cutout } else { Hierarchical::Stacked };
            cfg.mode = match f[6] { "pixel" => FitMode::Pixel, "polygon" => FitMode::Polygon, _ => FitMode::Spline };
            match f[7] {
                "photo" => { cfg.filter_speckle=10; cfg.color_precision=8; cfg.layer_difference=48; cfg.corner_threshold=180; },
                "detail" => { cfg.filter_speckle=0; cfg.color_precision=8; cfg.layer_difference=0; },
                "adaptive" => cfg.binary_adaptive=true,
                "quant8" => cfg.max_colors=Some(8),
                "fine" => { cfg.color_precision=8; cfg.layer_difference=4; },
                "keep" => cfg.filter_speckle=0,
                _ => ()
            }
            let pipeline = cfg.build().map_err(|e| e.to_string())?;
            let build_ms = ms(t);
            for i in -warm..repeat {
                let t = Instant::now();
                let doc = pipeline.run(&image).map_err(|e| e.to_string())?;
                let trace = ms(t);
                let t = Instant::now();
                let svg = pipeline.writer.write(&doc);
                let write = ms(t);
                let t = Instant::now();
                let seg = pipeline.segment(&image).map_err(|e| e.to_string())?;
                let segment = ms(t);
                let t = Instant::now();
                let _ = pipeline.finish(&seg).map_err(|e| e.to_string())?;
                let finish = ms(t);
                if i >= 0 {
                    if i == 0 { fs::write(output.join(format!("{}.svg", f[0])), svg).unwrap(); }
                    log.push_str(&format!("{}\t{}\t{decode:.4}\t{build_ms:.4}\t{trace:.4}\t{write:.4}\t{segment:.4}\t{finish:.4}\tok\n", f[0], i));
                }
            }
            Ok(())
        }));
        match result {
            Ok(Ok(())) => (),
            Ok(Err(e)) => log.push_str(&format!("{}\t-1\t0\t0\t0\t0\t0\t0\t{}\n", f[0], e.replace(['\n','\t'], " "))),
            Err(_) => log.push_str(&format!("{}\t-1\t0\t0\t0\t0\t0\t0\tpanic\n", f[0])),
        }
        fs::write(output.join("timings.tsv"), &log).unwrap();
    }
}
