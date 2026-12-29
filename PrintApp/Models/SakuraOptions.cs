namespace ZplPrinter.Models;

public class CartonDeliveryAddressMapping
{
    // Địa chỉ đầy đủ từ hệ thống (so sánh không phân biệt hoa thường, bỏ khoảng trắng đầu/cuối)
    public string Address { get; set; } = "";
    public string Line1 { get; set; } = "";
    public string Line2 { get; set; } = "";
    public string Line3 { get; set; } = "";
}

public class CartonDeliveryOptions
{
    public const string Section = "CartonDelivery";
    public List<CartonDeliveryAddressMapping> AddressMappings { get; set; } = new();
}
