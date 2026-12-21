//! OS のファイルシステムに触れる処理。コアのほかの部分は、OS に触れずにここを通す。

use std::io::ErrorKind;
use std::path::Path;

/// `path` にファイルもフォルダもリンクも無いと分かったら `true`。
///
/// 読む権限が無い、ネットワークにつながらないなど、あるかを確かめられないだけのときは `false`。
/// リンクは、リンク先ではなく、リンクそのものがあるかを見る。
pub(crate) fn is_missing(path: &Path) -> bool {
    match std::fs::symlink_metadata(path) {
        Ok(_) => false,
        Err(error) => matches!(error.kind(), ErrorKind::NotFound | ErrorKind::NotADirectory),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn あるファイルとフォルダは_無いとは言わない() {
        let dir = tempfile::tempdir().unwrap();
        let file = dir.path().join("a.txt");
        std::fs::write(&file, "").unwrap();

        assert!(!is_missing(&file));
        assert!(!is_missing(dir.path()));
    }

    #[test]
    fn 無いファイルと_無いフォルダの中と_ファイルの下のパスは_無い() {
        let dir = tempfile::tempdir().unwrap();
        let file = dir.path().join("a.txt");
        std::fs::write(&file, "").unwrap();

        assert!(is_missing(&dir.path().join("b.txt")));
        assert!(is_missing(&dir.path().join("nothing").join("c.txt")));
        assert!(is_missing(&file.join("c.txt")));
    }

    #[cfg(unix)]
    #[test]
    fn リンク先の無いリンクは_無いとは言わない() {
        let dir = tempfile::tempdir().unwrap();
        let link = dir.path().join("link");
        std::os::unix::fs::symlink(dir.path().join("nothing"), &link).unwrap();

        assert!(!is_missing(&link));
    }
}
