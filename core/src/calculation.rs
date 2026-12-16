//! 四則演算の式の計算。

use std::fmt;

/// 式を計算した結果。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct Calculation {
    /// 結果の数。桁区切りを含まず、そのまま式に打ち直せる。
    pub value: String,

    /// 見せるための結果の数。整数部を 3 桁ごとに `,` で区切る。
    pub display: String,

    /// 結果を丸めたかどうか。
    pub is_rounded: bool,
}

/// [`calculate`] が結果を出せない理由。
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Error)]
pub enum CalculationError {
    /// 入力が式でない。計算するところの無い入力（数だけ）と、途中までの式も含む。
    NotAnExpression,

    /// 0 で割っている。
    DivisionByZero,

    /// 数か、計算の途中の値が、扱える大きさや細かさを超えている。
    OutOfRange,
}

impl fmt::Display for CalculationError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::NotAnExpression => f.write_str("not an expression"),
            Self::DivisionByZero => f.write_str("division by zero"),
            Self::OutOfRange => f.write_str("out of range"),
        }
    }
}

impl std::error::Error for CalculationError {}

/// 四則演算の式 `expression` を計算する。
///
/// 式に書けるのは、数（整数と小数。`.5` のように整数部を省ける）、`+` `-` `*` `/`、
/// かっこ、数とかっこの前の符号。`*` は `×`、`/` は `÷` とも書ける。全角の数字と記号、
/// 引き算の `−`（U+2212）と `ー`（長音。日本語の入力で `-` のキーが打つ）も同じ意味で読む。
/// 数と記号の間の空白は無視する。
///
/// `*` と `/` を `+` と `-` より先に、同じ優先順位のものは左から計算する。
/// 途中の値は丸めない。`0.1 + 0.2` は `0.3` に、`1 / 3 * 3` は `1` になる。
/// 結果は、小数第 10 位までに収まらないときに、小数第 10 位に四捨五入する。
///
/// 結果を出せないときは、次のエラーを返す。
///
/// - `CalculationError::NotAnExpression`: 式として読めない。演算子が 1 つも無い入力
///   （`42`、`-5`、`(42)`）、途中までの式（`1 +`）、かっこの入れ子が 64 段を超える式も含む。
/// - `CalculationError::DivisionByZero`: 0 で割っている。
/// - `CalculationError::OutOfRange`: 数か途中の値が、扱える範囲を超えている。
///   扱えるのは、約分した分数の分子と分母が、どちらも符号付きの 128 ビット（およそ 38 桁）に
///   収まる値。
///
/// 式として読めない入力は、0 で割っていても範囲を超えていても `NotAnExpression` になる。
/// 残りの 2 つが重なるときは、先に計算するところのものを返す。
#[uniffi::export]
pub fn calculate(expression: &str) -> Result<Calculation, CalculationError> {
    let mut parser = Parser {
        chars: expression.chars().map(normalize).peekable(),
        depth: 0,
        has_operator: false,
    };

    let value = parser.sum().ok_or(CalculationError::NotAnExpression)?;
    if parser.peek().is_some() || !parser.has_operator {
        return Err(CalculationError::NotAnExpression);
    }

    value.map(Ratio::into_calculation)
}

const FRACTION_DIGITS: u32 = 10;

const MAX_DEPTH: usize = 64;

/// 全角の数字と記号、同じ意味の別の記号を、ASCII のものにする。
fn normalize(c: char) -> char {
    match c {
        '０'..='９' => char::from(b'0' + (c as u32 - '０' as u32) as u8),
        '＋' => '+',
        '－' | '\u{2212}' | 'ー' => '-',
        '＊' | '×' => '*',
        '／' | '÷' => '/',
        '（' => '(',
        '）' => ')',
        '．' => '.',
        _ => c,
    }
}

/// 式として読めた部分の値。計算できなかったときは、その理由。
type Value = Result<Ratio, CalculationError>;

/// 式を読みながら計算する。
///
/// 読む操作は、式として読めないときに `None` を返す。計算できないことが分かっても、
/// 式として読めるかを最後まで確かめるために、読み進める。
struct Parser<I: Iterator<Item = char>> {
    chars: std::iter::Peekable<I>,
    depth: usize,
    has_operator: bool,
}

impl<I: Iterator<Item = char>> Parser<I> {
    /// 空白を飛ばして、次の文字を見る。
    fn peek(&mut self) -> Option<char> {
        while self.chars.next_if(|c| c.is_whitespace()).is_some() {}

        self.chars.peek().copied()
    }

    fn sum(&mut self) -> Option<Value> {
        let mut left = self.product()?;

        loop {
            let operation = match self.peek() {
                Some('+') => Ratio::add,
                Some('-') => Ratio::subtract,
                _ => return Some(left),
            };
            self.chars.next();
            self.has_operator = true;

            let right = self.product()?;
            left = left.and_then(|left| operation(left, right?));
        }
    }

    fn product(&mut self) -> Option<Value> {
        let mut left = self.signed()?;

        loop {
            let operation = match self.peek() {
                Some('*') => Ratio::multiply,
                Some('/') => Ratio::divide,
                _ => return Some(left),
            };
            self.chars.next();
            self.has_operator = true;

            let right = self.signed()?;
            left = left.and_then(|left| operation(left, right?));
        }
    }

    fn signed(&mut self) -> Option<Value> {
        let mut is_negative = false;
        loop {
            match self.peek() {
                Some('+') => {}
                Some('-') => is_negative = !is_negative,
                _ => break,
            }
            self.chars.next();
        }

        let value = self.primary()?;

        Some(if is_negative {
            value.and_then(Ratio::negate)
        } else {
            value
        })
    }

    fn primary(&mut self) -> Option<Value> {
        match self.peek()? {
            '(' => {
                // 入れ子の分だけ再帰するので、深さを限ってスタックを使い切らないようにする。
                if self.depth == MAX_DEPTH {
                    return None;
                }
                self.chars.next();

                self.depth += 1;
                let value = self.sum()?;
                self.depth -= 1;

                (self.peek()? == ')').then(|| self.chars.next())?;
                Some(value)
            }
            c if c.is_ascii_digit() || c == '.' => self.number(),
            _ => None,
        }
    }

    fn number(&mut self) -> Option<Value> {
        let mut numerator = Some(0i128);
        let mut denominator = Some(1i128);
        let mut push = |digit: char, is_fraction: bool| {
            let digit = i128::from(digit.to_digit(10).expect("数字だけを渡す"));

            numerator = numerator
                .and_then(|n| n.checked_mul(10))
                .and_then(|n| n.checked_add(digit));
            if is_fraction {
                denominator = denominator.and_then(|d| d.checked_mul(10));
            }
        };

        let mut has_integer_part = false;
        while let Some(digit) = self.chars.next_if(char::is_ascii_digit) {
            push(digit, false);
            has_integer_part = true;
        }

        if self.chars.next_if_eq(&'.').is_some() {
            let mut has_fraction_part = false;
            while let Some(digit) = self.chars.next_if(char::is_ascii_digit) {
                push(digit, true);
                has_fraction_part = true;
            }

            if !has_fraction_part {
                return None;
            }
        } else if !has_integer_part {
            return None;
        }

        Some(match (numerator, denominator) {
            (Some(numerator), Some(denominator)) => Ok(Ratio::new(numerator, denominator)),
            _ => Err(CalculationError::OutOfRange),
        })
    }
}

/// 既約の分数。分母は正。
///
/// 2 進の浮動小数点数では `0.1` を正確に表せず、10 進の小数では `1 / 3` を正確に
/// 表せない。四則演算の途中の値を誤差なく持てるよう、分数で持つ。
#[derive(Debug, Clone, Copy)]
struct Ratio {
    numerator: i128,
    denominator: i128,
}

impl Ratio {
    /// `denominator` は正。
    fn new(numerator: i128, denominator: i128) -> Self {
        let divisor = gcd(numerator, denominator);

        Self {
            numerator: numerator / divisor,
            denominator: denominator / divisor,
        }
    }

    fn add(self, other: Self) -> Value {
        // 分母をそのまま掛けると、通分で済む場合にも桁があふれる。
        let divisor = gcd(self.denominator, other.denominator);
        let scale_of_self = other.denominator / divisor;
        let scale_of_other = self.denominator / divisor;

        let numerator = self
            .numerator
            .checked_mul(scale_of_self)
            .zip(other.numerator.checked_mul(scale_of_other))
            .and_then(|(a, b)| a.checked_add(b));
        let denominator = self.denominator.checked_mul(scale_of_self);

        Self::checked(numerator, denominator)
    }

    fn subtract(self, other: Self) -> Value {
        self.add(other.negate()?)
    }

    fn multiply(self, other: Self) -> Value {
        // 掛ける前に約分して、約分すれば収まる結果で桁があふれないようにする。
        let divisor_a = gcd(self.numerator, other.denominator);
        let divisor_b = gcd(other.numerator, self.denominator);

        let numerator = (self.numerator / divisor_a).checked_mul(other.numerator / divisor_b);
        let denominator = (self.denominator / divisor_b).checked_mul(other.denominator / divisor_a);

        Self::checked(numerator, denominator)
    }

    fn divide(self, other: Self) -> Value {
        if other.numerator == 0 {
            return Err(CalculationError::DivisionByZero);
        }

        let reciprocal = if other.numerator > 0 {
            Self {
                numerator: other.denominator,
                denominator: other.numerator,
            }
        } else {
            Self {
                numerator: -other.denominator,
                denominator: other
                    .numerator
                    .checked_neg()
                    .ok_or(CalculationError::OutOfRange)?,
            }
        };

        self.multiply(reciprocal)
    }

    fn negate(self) -> Value {
        Self::checked(self.numerator.checked_neg(), Some(self.denominator))
    }

    fn checked(numerator: Option<i128>, denominator: Option<i128>) -> Value {
        match (numerator, denominator) {
            (Some(numerator), Some(denominator)) => Ok(Self::new(numerator, denominator)),
            _ => Err(CalculationError::OutOfRange),
        }
    }

    fn into_calculation(self) -> Calculation {
        let numerator = self.numerator.unsigned_abs();
        let denominator = self.denominator.unsigned_abs();

        let mut integer = numerator / denominator;
        let mut remainder = numerator % denominator;

        let mut fraction = 0u64;
        for _ in 0..FRACTION_DIGITS {
            // `remainder * 10` は u128 を超えうるので、足して求める。
            // 分母は i128 に収まるので、分母より小さい 2 つの和は u128 に収まる。
            let mut digit = 0;
            let mut rest = 0;
            for _ in 0..10 {
                rest += remainder;
                if rest >= denominator {
                    rest -= denominator;
                    digit += 1;
                }
            }

            fraction = fraction * 10 + digit;
            remainder = rest;
        }

        let is_rounded = remainder != 0;
        if remainder >= denominator - remainder {
            fraction += 1;
            if fraction == 10u64.pow(FRACTION_DIGITS) {
                fraction = 0;
                integer += 1;
            }
        }

        let sign = if self.numerator < 0 && (integer, fraction) != (0, 0) {
            "-"
        } else {
            ""
        };
        let fraction = if fraction == 0 {
            String::new()
        } else {
            let digits = format!("{fraction:0width$}", width = FRACTION_DIGITS as usize);
            format!(".{}", digits.trim_end_matches('0'))
        };
        let integer = integer.to_string();

        Calculation {
            value: format!("{sign}{integer}{fraction}"),
            display: format!("{sign}{}{fraction}", group(&integer)),
            is_rounded,
        }
    }
}

/// `a` と `b` の最大公約数。`b` は正。
fn gcd(a: i128, b: i128) -> i128 {
    let mut a = a.unsigned_abs();
    let mut b = b.unsigned_abs();
    while b != 0 {
        (a, b) = (b, a % b);
    }

    // 正の `b` を割り切るので、i128 に収まる。
    a as i128
}

/// 数字の並びを、末尾から 3 桁ごとに `,` で区切る。
fn group(digits: &str) -> String {
    let mut grouped = String::new();
    for (i, digit) in digits.chars().enumerate() {
        if i > 0 && (digits.len() - i).is_multiple_of(3) {
            grouped.push(',');
        }
        grouped.push(digit);
    }

    grouped
}

#[cfg(test)]
mod tests {
    use super::*;

    fn value(expression: &str) -> String {
        calculate(expression)
            .unwrap_or_else(|error| panic!("{expression}: {error}"))
            .value
    }

    fn error(expression: &str) -> CalculationError {
        calculate(expression).expect_err(expression)
    }

    #[test]
    fn 足し算と引き算と掛け算と割り算ができる() {
        assert_eq!(value("1+2"), "3");
        assert_eq!(value("5-8"), "-3");
        assert_eq!(value("6*7"), "42");
        assert_eq!(value("84/2"), "42");
    }

    #[test]
    fn 同じ優先順位の演算は_左から計算する() {
        assert_eq!(value("10-4-3"), "3");
        assert_eq!(value("24/4/2"), "3");
        assert_eq!(value("8/4*2"), "4");
    }

    #[test]
    fn 掛け算と割り算を_足し算と引き算より先に計算する() {
        assert_eq!(value("1+2*3"), "7");
        assert_eq!(value("10-6/2"), "7");
        assert_eq!(value("2*3+4*5"), "26");
    }

    #[test]
    fn かっこの中を先に計算する() {
        assert_eq!(value("(1+2)*3"), "9");
        assert_eq!(value("2*(3+(4-1))"), "12");
        assert_eq!(value("(1+2)"), "3");
    }

    #[test]
    fn 数とかっこの前に符号を付けられる() {
        assert_eq!(value("-1+3"), "2");
        assert_eq!(value("+1+3"), "4");
        assert_eq!(value("2*-3"), "-6");
        assert_eq!(value("2--3"), "5");
        assert_eq!(value("-(1+2)"), "-3");
        assert_eq!(value("--2+1"), "3");
    }

    #[test]
    fn 空白は無視する() {
        assert_eq!(value(" 1 +  2\t* 3 "), "7");
        assert_eq!(value("1\u{3000}+\u{3000}2"), "3");
    }

    #[test]
    fn 全角の数字と記号も_同じ意味で使える() {
        assert_eq!(value("１＋２"), "3");
        assert_eq!(value("５－３"), "2");
        assert_eq!(value("３＊４"), "12");
        assert_eq!(value("６／３"), "2");
        assert_eq!(value("（１．５＋２．５）＊２"), "8");
    }

    #[test]
    fn 掛け算と割り算の記号と_日本語の入力で打たれる引き算の記号も使える() {
        assert_eq!(value("3×4"), "12");
        assert_eq!(value("8÷2"), "4");
        assert_eq!(value("5\u{2212}3"), "2");
        assert_eq!(value("５ー３"), "2");
    }

    #[test]
    fn 小数を_誤差なく計算する() {
        assert_eq!(value("0.1+0.2"), "0.3");
        assert_eq!(value("0.1*3"), "0.3");
        assert_eq!(value("1.1-1"), "0.1");
        assert_eq!(value("1/4"), "0.25");
        assert_eq!(value("0.3/0.1"), "3");
    }

    #[test]
    fn 小数は_整数部を省いて書ける() {
        assert_eq!(value(".5+.5"), "1");
        assert_eq!(value("1-.25"), "0.75");
    }

    #[test]
    fn 末尾の_0_は見せない() {
        assert_eq!(value("1.50+1"), "2.5");
        assert_eq!(value("1.5*2"), "3");
        assert_eq!(value("0.5-0.5"), "0");
    }

    #[test]
    fn 小数点の後に数字が無い数は_式でない() {
        for input in ["1.+2", ".+1", "1+.", "1..2+1", "1.2.3+1"] {
            assert_eq!(error(input), CalculationError::NotAnExpression, "{input}");
        }
    }

    #[test]
    fn 割り切れない結果は_小数第_10_位に四捨五入する() {
        assert_eq!(value("1/3"), "0.3333333333");
        assert_eq!(value("2/3"), "0.6666666667");
        assert_eq!(value("-2/3"), "-0.6666666667");
        assert_eq!(value("0.00000000005*1"), "0.0000000001");
        assert_eq!(value("0.00000000004*1"), "0");
        assert_eq!(value("0.99999999999+0"), "1");
    }

    #[test]
    fn 丸めて_0_になった結果に_符号を付けない() {
        assert_eq!(value("-0.00000000004*1"), "0");
        assert_eq!(value("0*-1"), "0");
    }

    #[test]
    fn 途中の値は丸めない() {
        assert_eq!(value("1/3*3"), "1");
        assert_eq!(value("1/3+1/3+1/3"), "1");
    }

    #[test]
    fn 丸めたかどうかが分かる() {
        assert!(calculate("1/3").unwrap().is_rounded);
        assert!(calculate("0.00000000004*1").unwrap().is_rounded);

        assert!(!calculate("1/8").unwrap().is_rounded);
        assert!(!calculate("1/3*3").unwrap().is_rounded);
        assert!(!calculate("0.0000000001*1").unwrap().is_rounded);
    }

    #[test]
    fn 見せるための結果は_整数部を_3_桁ごとに区切る() {
        let display = |expression| calculate(expression).unwrap().display;

        assert_eq!(display("100+23"), "123");
        assert_eq!(display("999+1"), "1,000");
        assert_eq!(display("1000*1000"), "1,000,000");
        assert_eq!(display("-123456-1"), "-123,457");
        assert_eq!(display("1234.5678*1"), "1,234.5678");
        assert_eq!(display("1/3"), "0.3333333333");

        assert_eq!(value("1000*1000"), "1000000");
    }

    #[test]
    fn _0_で割る式は_0_で割っていることが分かる() {
        for input in ["1/0", "1÷0", "0/0", "1/0.0", "1/(2-2)", "1+2/(1-1)*3"] {
            assert_eq!(error(input), CalculationError::DivisionByZero, "{input}");
        }
    }

    #[test]
    fn _0_で割っていても_途中までの式は_式でない() {
        for input in ["1/0+", "1/0+a", "(1/0"] {
            assert_eq!(error(input), CalculationError::NotAnExpression, "{input}");
        }
    }

    #[test]
    fn 扱える大きさを超える数と結果は_範囲の外になる() {
        let max = i128::MAX.to_string();

        assert_eq!(value(&format!("{max}-1")), (i128::MAX - 1).to_string());
        assert_eq!(value(&format!("-{max}-1")), i128::MIN.to_string());

        assert_eq!(error(&format!("{max}+1")), CalculationError::OutOfRange);
        assert_eq!(error(&format!("{max}0+1")), CalculationError::OutOfRange);
        assert_eq!(
            error("99999999999999999999*99999999999999999999"),
            CalculationError::OutOfRange
        );
        assert_eq!(
            error(&format!("0.{}1+1", "0".repeat(40))),
            CalculationError::OutOfRange
        );
    }

    #[test]
    fn 結果を出せない理由が複数あるときは_先に計算するところのものになる() {
        let max = i128::MAX.to_string();

        assert_eq!(
            error(&format!("1/0+{max}0")),
            CalculationError::DivisionByZero
        );
        assert_eq!(error(&format!("{max}0+1/0")), CalculationError::OutOfRange);
    }

    #[test]
    fn 長い式も計算する() {
        let sum = vec!["1"; 10_000].join("+");
        assert_eq!(value(&sum), "10000");

        let signs = format!("{}1+1", "-".repeat(10_001));
        assert_eq!(value(&signs), "0");
    }

    #[test]
    fn かっこの入れ子は_64_段まで読む() {
        let nested = |depth: usize| format!("{}1+1{}", "(".repeat(depth), ")".repeat(depth));

        assert_eq!(value(&nested(64)), "2");
        assert_eq!(error(&nested(65)), CalculationError::NotAnExpression);
        assert_eq!(error(&nested(100_000)), CalculationError::NotAnExpression);
    }

    #[test]
    fn 計算するところの無い入力は_式でない() {
        for input in ["", "  ", "42", "3.14", "-5", "+5", "(42)", "-(42)", "((1))"] {
            assert_eq!(error(input), CalculationError::NotAnExpression, "{input}");
        }
    }

    #[test]
    fn 途中までの式は_式でない() {
        for input in [
            "1+", "1 +", "*2", "1+*2", "(1+2", "1+2)", "()", "1+()", "1 2", "2(3)",
        ] {
            assert_eq!(error(input), CalculationError::NotAnExpression, "{input}");
        }
    }

    #[test]
    fn 数と演算子とかっこ以外を含む入力は_式でない() {
        for input in [
            "cal", "1+a", "a+1", "1+2=", "2^3", "5%2", "1,000+1", "1e3+1",
        ] {
            assert_eq!(error(input), CalculationError::NotAnExpression, "{input}");
        }
    }
}
