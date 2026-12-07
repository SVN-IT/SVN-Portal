using Toast.Web.Features.LabelTemplate;

namespace Toast.Tests;

// {KEY[a]} / {KEY[a-b]}: 1 phần của biến (mẫu POP: số dưới UPC-A in Arial thành 4 cụm)
public class ZplVariablesTests
{
    const string Zpl = "^FD{UNIT_UPC}^FS^FD{UNIT_UPC[1]}^FS^FD{UNIT_UPC[2-6]}^FS^FD{UNIT_UPC[7-11]}^FS^FD{unit_upc[12]}^FS";

    static List<LabelVariable> Values(string v) => [new LabelVariable { Key = "UNIT_UPC", Value = v }];

    [Fact]
    public void Slice_splits_one_variable()
    {
        Assert.Equal("^FD745883786176^FS^FD7^FS^FD45883^FS^FD78617^FS^FD6^FS", ZplVariables.Apply(Zpl, Values("745883786176")));
    }

    [Fact]
    public void Slice_is_one_key_and_short_value_leaves_blank()
    {
        Assert.Equal(["UNIT_UPC"], ZplVariables.ExtractKeys(Zpl));
        Assert.Equal("^FD7458^FS^FD7^FS^FD458^FS^FD^FS^FD^FS", ZplVariables.Apply(Zpl, Values("7458")));
        // Chưa có giá trị: giữ nguyên chữ để xem trước / báo thiếu
        Assert.Equal(Zpl, ZplVariables.Apply(Zpl, []));
    }

    // :UPC = 11 số đầu + số kiểm tra tự tính (nhập 11 số như CodeSoft, hoặc 12 số gõ sai số cuối)
    [Theory]
    [InlineData("74588378617")]
    [InlineData("745883786176")]
    [InlineData("745883786170")]
    public void Upc_adds_check_digit(string value)
    {
        const string upc = "^FD{UNIT_UPC}^FS^FD{UNIT_UPC:UPC[1]}^FS^FD{UNIT_UPC:UPC[2-6]}^FS^FD{UNIT_UPC:UPC[7-11]}^FS^FD{UNIT_UPC:UPC[12]}^FS";
        Assert.Equal(["UNIT_UPC"], ZplVariables.ExtractKeys(upc));
        Assert.Equal($"^FD{value}^FS^FD7^FS^FD45883^FS^FD78617^FS^FD6^FS", ZplVariables.Apply(upc, Values(value)));
        Assert.Equal("ABC", ZplVariables.UpcA("ABC"));
    }
}
