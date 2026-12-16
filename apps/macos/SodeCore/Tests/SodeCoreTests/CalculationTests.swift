import SodeCore
import Testing

@Test func 式を計算して_結果を受け取る() throws {
    let sum = try calculate(expression: "0.1 + 0.2")
    #expect(sum.value == "0.3")
    #expect(sum.display == "0.3")
    #expect(!sum.isRounded)

    let quotient = try calculate(expression: "１０００００ ÷ ３")
    #expect(quotient.value == "33333.3333333333")
    #expect(quotient.display == "33,333.3333333333")
    #expect(quotient.isRounded)
}

@Test func 結果を出せない理由を_エラーで受け取る() {
    #expect(throws: CalculationError.NotAnExpression) { try calculate(expression: "42") }
    #expect(throws: CalculationError.DivisionByZero) { try calculate(expression: "1 / 0") }
    #expect(throws: CalculationError.OutOfRange) {
        try calculate(expression: "99999999999999999999 * 99999999999999999999")
    }
}
