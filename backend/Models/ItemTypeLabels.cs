using Fiora.Domain.Entities;

namespace Fiora.Models;

public static class ItemTypeLabels
{
    public static string GetLabel(ItemType itemType) => itemType switch
    {
        ItemType.CommonMedication => "Medicamento comum",
        ItemType.Antibiotic => "Antibiótico",
        ItemType.HighAlertMedication => "MAV",
        ItemType.Controlled => "Controlados",
        ItemType.Material => "Material",
        ItemType.MedicationsAndPharmaceuticalSolutions => "Medicamentos e soluções farmacêuticas",
        ItemType.MedicalSupplies => "Insumos médico-hospitalares",
        ItemType.OrthopedicImplantsAndFixation => "Implantes e componentes de fixação ortopédica",
        ItemType.ProtectiveEquipmentAndClothing => "Proteção e vestuário de segurança",
        ItemType.ClinicalEquipmentAndInstruments => "Equipamentos, instrumentais e acessórios assistenciais",
        ItemType.CleaningDisinfectionAndWaste => "Limpeza, desinfecção, lavanderia e resíduos",
        ItemType.OfficeSuppliesAndStationery => "Material de escritório, papelaria e impressos",
        ItemType.IdentificationAndLabeling => "Identificação e rotulagem",
        ItemType.ItMaintenanceAndInfrastructure => "Informática, manutenção e infraestrutura",
        ItemType.PackagingAndUtensils => "Embalagens, utensílios e utilidades",
        ItemType.HospitalLinenAndClothing => "Enxoval e vestuário hospitalar",
        ItemType.ClinicalNutritionAndFormulas => "Nutrição clínica e fórmulas alimentares",
        ItemType.AntisepsisAndPersonalHygiene => "Antissepsia e higiene pessoal",
        ItemType.DiagnosticAndLaboratorySupplies => "Diagnóstico, coleta e laboratório",
        ItemType.SterilizationAndProcessControl => "Esterilização e controle do processamento",
        ItemType.HemodialysisDevicesAndSupplies => "Dispositivos e insumos de hemodiálise",
        ItemType.HemodialysisBaseConcentrate => "Concentrado básico para hemodiálise",
        ItemType.HemodialysisAcidSolution => "Solução ácida para hemodiálise",
        ItemType.UnconfirmedUse => "Natureza de uso a confirmar",
        _ => itemType.ToString()
    };
}
